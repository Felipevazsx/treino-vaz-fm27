using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TreinoVaz;

/// v1.35.5: um erro apanhado e calado parece sucesso. Tudo o que lê ou grava dados passa por aqui: a falha vai para o log
/// (uma vez, não a cada tentativa), para o painel enquanto durar e para a auditoria do ciclo seguinte.
/// Não mexe no jogo, para se poder testar fora dele.
internal static class Falhas
{
    sealed class Falha { public string Erro; public bool Grave, Avisada; public int Vezes; }

    static readonly Dictionary<string, Falha> abertas = new();
    static readonly List<string> paraAuditoria = new();
    static readonly HashSet<string> porLer = new(StringComparer.OrdinalIgnoreCase);      // memórias que existem mas não se conseguiram ler
    static readonly object tranca = new();

    /// Faz e diz se correu bem. Grave = pode estragar uma decisão sobre um jogador.
    public static bool Tentar(string oQue, Action fazer, bool grave = false)
    {
        try { fazer(); }
        catch (Exception e) { Registar(oQue, e.Message, grave); return false; }
        Resolver(oQue);
        return true;
    }

    public static void Registar(string oQue, string erro, bool grave = false)
    {
        lock (tranca)
        {
            bool nova = !abertas.TryGetValue(oQue, out var f);
            if (nova) abertas[oQue] = f = new Falha();
            f.Vezes++; f.Grave |= grave;
            if (!nova && f.Erro == erro) return;
            f.Erro = erro;
            paraAuditoria.Add($"[{(f.Grave ? "GRAVE" : "ATENÇÃO")}] falhou: {oQue} ({erro})");
            Plugin.Log.LogWarning($"[Treino] FALHOU {oQue}: {erro}");
        }
    }

    static void Resolver(string oQue)
    {
        lock (tranca)
            if (abertas.Remove(oQue, out var f)) Plugin.Log.LogInfo($"[Treino] voltou a funcionar: {oQue} (tinha falhado {f.Vezes}x)");
    }

    /// v1.35.6: os scripts acabam o relatório com linhas "AVISO: ..." quando algo correu mal sem parar a conta. Um relatório sem elas limpa o painel.
    /// erro = o script parou: o que está no painel é do relatório anterior.
    public static void DoScript(string ficheiro, IEnumerable<string> linhas, string erro = null)
    {
        if (erro != null) { Registar("conta de " + ficheiro, erro, true); return; }
        var l = linhas.Where(x => x.StartsWith("AVISO: ")).Select(x => x.Substring(7)).ToList();
        if (l.Count > 0) Registar("conta de " + ficheiro, string.Join("; ", l)); else Resolver("conta de " + ficheiro);
    }

    /// Linha do painel; "" se está tudo bem.
    public static string Resumo()
    {
        lock (tranca)
            return abertas.Count == 0 ? "" : $"{abertas.Count} FALHA(S): " + string.Join(" | ", abertas.OrderByDescending(x => x.Value.Grave).Select(x => x.Key));
    }

    /// Falhas graves que o treinador ainda não viu no ecrã; null se não há. Cada uma avisa uma vez.
    public static string PorAvisar()
    {
        lock (tranca)
        {
            var l = abertas.Where(x => x.Value.Grave && !x.Value.Avisada).ToList();
            foreach (var x in l) x.Value.Avisada = true;
            return l.Count == 0 ? null : string.Join("; ", l.Select(x => x.Key));
        }
    }

    /// O que falhou desde a última auditoria, mesmo que já esteja resolvido: uma linha perdida não volta.
    public static List<string> ParaAuditoria()
    {
        lock (tranca) { var l = paraAuditoria.ToList(); paraAuditoria.Clear(); return l; }
    }

    /// Lê uma memória que depois vai ser regravada inteira. Se existir e não se conseguir ler, fica protegida: gravar por cima apagava-a.
    public static bool LerMemoria(string oQue, string arq, Action<string[]> ler)
    {
        lock (tranca) porLer.Remove(arq);
        if (!File.Exists(arq)) { Resolver("ler " + oQue); return true; }
        if (Tentar("ler " + oQue, () => ler(File.ReadAllLines(arq, Encoding.UTF8)), true)) return true;
        lock (tranca) porLer.Add(arq);
        return false;
    }

    /// Grava a memória inteira num ficheiro ao lado e só depois troca: se o jogo fechar a meio, fica a antiga.
    public static bool GravarMemoria(string oQue, string arq, IEnumerable<string> linhas)
    {
        lock (tranca)
            if (porLer.Contains(arq)) { Registar("gravar " + oQue, "a memória antiga não foi lida; não gravo por cima dela", true); return false; }
        return Tentar("gravar " + oQue, () =>
        {
            File.WriteAllLines(arq + ".novo", linhas, new UTF8Encoding(false));
            File.Move(arq + ".novo", arq, true);
        }, true);
    }
}
