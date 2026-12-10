using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace TreinoVaz;

internal sealed class Config
{
    public int IdadeMaxDupla = 23;
    public int CondicaoMinimaDupla = 90;
    public int CondicaoMinimaNormal = 75;
}

[BepInPlugin("vaz.fm27.treino", "Treino Vaz", "0.1.0")]
public class Plugin : BasePlugin
{
    internal static ManualLogSource Log;
    internal static Config Cfg = new();
    internal static string Pasta;

    public override void Load()
    {
        Log = base.Log;
        Pasta = Path.Combine(Paths.BepInExRootPath, "TreinoVaz");
        Directory.CreateDirectory(Pasta);
        Cfg.IdadeMaxDupla = Config.Bind("Intensidade", "IdadeMaximaDupla", 23, "Até esta idade, com risco baixo e boa condição, treina em Dupla Intensidade.").Value;
        Cfg.CondicaoMinimaDupla = Config.Bind("Intensidade", "CondicaoMinimaDupla", 90, "Condição física mínima (%) para Dupla Intensidade.").Value;
        Cfg.CondicaoMinimaNormal = Config.Bind("Intensidade", "CondicaoMinimaNormal", 75, "Abaixo desta condição (%) o jogador vai para Meia Intensidade.").Value;
        ClassInjector.RegisterTypeInIl2Cpp<Painel>();
        AddComponent<Painel>();
        Log.LogInfo("[Treino] Treino Vaz carregado. Botão no canto inferior esquerdo (ou F8).");
    }
}

public class Painel : MonoBehaviour
{
    public Painel(IntPtr p) : base(p) { }

    bool aberto, ocupado;
    string status = "Pronto.";
    readonly List<string> relatorio = new();
    Vector2 rolagem;
    List<Equipe> equipes;

    void Update()
    {
        Dados.Tick();
        try { if (Input.GetKeyDown(KeyCode.F8)) aberto = !aberto; } catch { }
    }

    void OnGUI()
    {
        if (!aberto)
        {
            if (GUI.Button(new Rect(8, Screen.height - 40, 130, 30), "⚽ Treino Vaz")) aberto = true;
            return;
        }
        float w = 620, h = Math.Min(640, Screen.height - 80);
        GUI.Box(new Rect(8, Screen.height - h - 8, w, h), "");
        GUILayout.BeginArea(new Rect(18, Screen.height - h + 2, w - 20, h - 20));
        GUILayout.Label("<b><size=16>TREINO VAZ</size></b>  — treino individual automático");
        GUILayout.Label(status);
        GUI.enabled = !ocupado;
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("✨ APLICAR TREINO (todas as equipes)", GUILayout.Height(36))) Rodar(aplicar: true);
        if (GUILayout.Button("Simular", GUILayout.Height(36), GUILayout.Width(90))) Rodar(aplicar: false);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Diagnóstico (para o Claude)")) Diagnostico();
        if (GUILayout.Button("Abrir pasta")) Application.OpenURL("file:///" + Plugin.Pasta.Replace('\\', '/'));
        if (GUILayout.Button("Fechar", GUILayout.Width(70))) aberto = false;
        GUILayout.EndHorizontal();
        GUI.enabled = true;
        rolagem = GUILayout.BeginScrollView(rolagem);
        foreach (var l in relatorio) GUILayout.Label(l);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    void ComEquipes(Action<List<Equipe>> entao)
    {
        Leitor.Equipes(l => { equipes = l; entao(l); });
    }

    void Rodar(bool aplicar)
    {
        ocupado = true; relatorio.Clear();
        status = "Lendo equipes...";
        ComEquipes(lista =>
        {
            if (lista.Count == 0) { Fim("Nenhuma equipe encontrada (abre um save e vai à tela Treino)."); return; }
            int total = 0, mudancas = 0;
            Proxima(0);

            void Proxima(int i)
            {
                if (i >= lista.Count)
                {
                    Fim(aplicar ? $"Feito: {mudancas} mudanças em {total} jogadores. Confere na tela Treino > Treino Individual."
                                : $"Simulação: {mudancas} mudanças sugeridas em {total} jogadores (nada foi gravado).");
                    return;
                }
                var eq = lista[i];
                status = $"Lendo {eq.Nome}...";
                Leitor.Jogadores(eq, jogs =>
                {
                    relatorio.Add($"<b>{eq.Nome}</b> ({jogs.Count} jogadores)");
                    var linhasCsv = new List<string>();
                    foreach (var j in jogs)
                    {
                        total++;
                        var p = Regras.Decidir(j, Plugin.Cfg);
                        var partes = new List<string>();
                        if (p.Intensidade.HasValue) partes.Add($"intensidade {j.IntensidadeAtual} → {p.Intensidade.Value.Nome} ({p.MotivoIntensidade})");
                        if (p.Foco != null) partes.Add($"foco {Vazio(j.FocoAtual)} → {p.Foco.Nome} ({p.MotivoFoco})");
                        int feitos = 0;
                        if (partes.Count > 0)
                        {
                            mudancas += partes.Count;
                            if (aplicar) feitos = Escritor.Aplicar(p);
                            relatorio.Add($"  {j.Nome}: " + string.Join("; ", partes) + (aplicar && feitos < partes.Count ? "  ⚠ não gravado" : ""));
                        }
                        linhasCsv.Add(Csv(DateTime.Now.ToString("yyyy-MM-dd HH:mm"), eq.Nome, j.Nome, j.Idade.ToString(), j.Posicao,
                            j.Nota?.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) ?? "", Regras.Condicao(j).ToString(), j.Risco,
                            j.FocoAtual, p.Foco?.Nome ?? j.FocoAtual, j.IntensidadeAtual, p.Intensidade?.Nome ?? j.IntensidadeAtual,
                            string.Join(" ", j.Atributos.Select(a => $"{a.Nome}={a.Valor}"))));
                    }
                    GravarHistorico(linhasCsv);
                    Dados.Depois(0.1f, () => Proxima(i + 1));
                });
            }
        });
    }

    void Diagnostico()
    {
        ocupado = true; relatorio.Clear(); status = "Gerando diagnóstico...";
        ComEquipes(lista =>
        {
            var sb = new StringBuilder();
            Proxima(0);
            void Proxima(int i)
            {
                if (i >= lista.Count)
                {
                    string arq = Path.Combine(Plugin.Pasta, "diagnostico.txt");
                    File.WriteAllText(arq, sb.ToString(), Encoding.UTF8);
                    Fim("Diagnóstico gravado em " + arq);
                    return;
                }
                var eq = lista[i];
                status = $"Diagnóstico: {eq.Nome}...";
                Leitor.Jogadores(eq, jogs =>
                {
                    sb.AppendLine($"=== EQUIPE {eq.Nome} id={eq.Id} principal={eq.Principal} jogadores={jogs.Count}");
                    foreach (var j in jogs)
                    {
                        sb.AppendLine($"--- {j.Nome}");
                        foreach (var kv in j.Bruto) sb.AppendLine($"  {kv.Key}\t{Corta(kv.Value, 3000)}");
                        sb.AppendLine("  FOCOS\t" + string.Join(" | ", j.Focos.Select(f => f.Nome + "[" + string.Join(",", f.Atributos) + "]")));
                        sb.AppendLine("  INTENS\t" + string.Join(" | ", j.Intensidades.Select(x => x.Nome)));
                        sb.AppendLine("  ATRIB\t" + string.Join(" | ", j.Atributos.Select(a => $"{a.Nome}={a.Valor}({a.CategoriaBruta})")));
                    }
                    Dados.Depois(0.1f, () => Proxima(i + 1));
                });
            }
        });
    }

    void Fim(string s) { status = s; ocupado = false; relatorio.Add(s); Plugin.Log.LogInfo("[Treino] " + s); }

    static string Vazio(string s) => string.IsNullOrWhiteSpace(s) ? "(nenhum)" : s;
    static string Corta(string s, int n) => s.Length <= n ? s : s.Substring(0, n) + "…";
    static string Csv(params string[] c) => string.Join(";", c.Select(x => (x ?? "").Replace(";", ",").Replace("\n", " ")));

    static void GravarHistorico(List<string> linhas)
    {
        string arq = Path.Combine(Plugin.Pasta, "historico.csv");
        if (!File.Exists(arq))
            File.WriteAllText(arq, "data;equipe;jogador;idade;posicao;nota_treino;condicao;risco;foco_antes;foco_depois;intensidade_antes;intensidade_depois;atributos\n", Encoding.UTF8);
        File.AppendAllLines(arq, linhas, Encoding.UTF8);
    }
}
