using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FM.GamePlugin;
using SI.Core;
using SI.Interop;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.12.0: sugestão de onze e banco para o próximo jogo (escalacao\escalar.py lê o save) e, desde a v1.13.0, a escalação posta na tática.
internal static class Escalacao
{
    public static string Script = @"C:\FM27\FM27-Treino-Vaz\escalacao\escalar.py";

    public sealed record Linha(string Tipo, string Lugar, string Nome, string Idade, string Ca, string Condicao, string Minutos, string Nota, long Id);
    public static readonly List<Linha> Lista = new();
    public static string Jogo = "", Data = "", Jovens = "", DataSave = "", Frase = "";      // Data = dia do jogo a que a sugestão se refere; DataSave = dia do save usado
    public static long SaveLido;     // hora do save de onde saiu a sugestão (ms desde 1970, UTC)
    public static bool ACalcular;
    public static void Esquecer() { Lista.Clear(); Jogo = Data = Jovens = DataSave = Frase = ""; SaveLido = 0; }

    /// v1.35.4: o dia do próximo jogo, dito pelo jogo (dd/MM/yyyy).
    public static string JogoAoVivo = "";

    /// O calendário do último save tem jogo nosso neste dia (dd/MM/yyyy)?
    /// v1.35.6: null = a lista de datas existe mas não se leu.
    public static bool? HaJogo(string dia)
    {
        if (dia == JogoAoVivo) return true;
        bool ha = false;
        return Falhas.LerMemoria("dias de jogo", Path.Combine(Plugin.Pasta, "escalacao-datas.txt"), t => ha = t.Any(l => l.Trim() == dia)) ? ha : null;
    }

    /// v1.29.1: a sugestão guardada foi feita por esta versão da conta? Se os scripts são mais novos ou falta o plano, é preciso refazê-la.
    public static bool ContaAtual()
    {
        try
        {
            string painel = Path.Combine(Plugin.Pasta, "escalacao-painel.txt");
            if (!File.Exists(painel) || !File.Exists(Path.Combine(Plugin.Pasta, "evolucao-painel.txt"))) return false;
            var feita = File.GetLastWriteTimeUtc(painel);
            return Directory.GetFiles(Path.GetDirectoryName(Script), "*.py").All(f => File.GetLastWriteTimeUtc(f) <= feita);
        }
        catch { return false; }      // sem aviso: na dúvida refaz a conta, só demora mais
    }

    /// Hora do save mais recente (o mesmo que o script escolhe), ou 0.
    public static long SaveMaisRecente()
    {
        long r = 0;
        Falhas.Tentar("ver a pasta dos saves", () =>
        {
            string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sports Interactive", "Football Manager 27", "games");
            r = new DirectoryInfo(p).GetFiles("*.fm").Where(f => !f.Name.Contains("overwrite backup")).Select(f => new DateTimeOffset(f.LastWriteTimeUtc).ToUnixTimeMilliseconds()).DefaultIfEmpty(0).Max();
        });
        return r;
    }

    /// Lê os lugares da tática e depois o save. `fim` recebe o erro, ou null.
    public static void Calcular(Action<string> fim)
    {
        if (ACalcular || Contratacoes.ARodar) { fim("Onze: já estou a ler o save."); return; }
        ACalcular = true; float t0 = UnityEngine.Time.unscaledTime, t1 = 0, t2 = 0;
        GravarLugares((ok, _) =>
        {
            if (!ok || Contratacoes.ARodar) { ACalcular = false; fim("Onze: não consegui ler os 11 lugares da tática. Abre a tática; se o onze estiver vazio, usa a Escolha Rápida uma vez. Depois clica outra vez."); return; }
            // v1.19.0: antes da conta, o estado de hoje lido do jogo. Sem ele, a conta usa só o save (e a trava da data decide).
            t1 = UnityEngine.Time.unscaledTime;
            Vivo.Gravar(vivo =>
            {
            t2 = UnityEngine.Time.unscaledTime;
            if (Contratacoes.ARodar) { ACalcular = false; fim("Onze: já estou a ler o save, clica outra vez daqui a pouco."); return; }
            Contratacoes.Executar(Script, "escalacao.txt", (linhas, erro) =>
            {
                ACalcular = false;
                Plugin.Log.LogInfo($"[Treino] TEMPO: onze, tática {t1 - t0:0.0} s, estado de hoje {t2 - t1:0.0} s, conta {UnityEngine.Time.unscaledTime - t2:0.0} s.");
                if (erro == null) try { Ler(); } catch (Exception e) { erro = "Onze: " + e.Message; }
                Plugin.Log.LogInfo("[Treino] onze: " + (erro ?? $"{Lista.Count} jogadores para {Jogo}"));
                fim(erro);
            });
            });
        });
    }

    /// Grava as posições com e sem bola de cada lugar, lidas do jogo: o save não diz bem quem defende onde (visto em 25/12/2026).
    public static void GravarLugares(Action<bool, bool> fim) => Leitor.Equipes(l =>
    {
        var eq = l.FirstOrDefault(x => x.Principal);
        if (eq == null) { fim(false, false); return; }
        Tatica.Lugares(eq, (x, _) =>
        {
            bool ok = false, mudou = true;
            try
            {
                string f = Path.Combine(Plugin.Pasta, "escalacao-lugares.txt");
                // v1.28.0: quem foi vendido ou emprestado deixa o lugar vazio e o jogo não o devolve. Se os outros batem com a última leitura, a tática é a mesma e uso-a
                var antes = File.Exists(f) ? File.ReadAllLines(f).ToList() : new List<string>();
                if (LugaresRegra.MesmaTatica(antes, x.Select(z => (z.Indice, z.Posicao, z.PosicaoSemBola)).ToList()))
                { Plugin.Log.LogInfo($"[Treino] onze: {11 - x.Count} lugares vazios, a tática é a da última leitura"); fim(true, false); return; }
                string novo = string.Join("\n", x.OrderBy(z => z.Indice).Select(z => $"{z.Indice}\t{z.Posicao}\t{z.PosicaoSemBola}"));
                ok = x.Count == 11;
                mudou = !File.Exists(f) || File.ReadAllText(f) != novo;
                if (ok && mudou) File.WriteAllText(f, novo);
                Plugin.Log.LogInfo("[Treino] onze, lugares: " + string.Join(", ", x.Select(z => $"{z.Indice}={Tatica.SoLugar(z.Posicao)}/{Tatica.SoLugar(z.PosicaoSemBola)}")));
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Treino] onze, lugares: " + e.Message); }
            fim(ok, mudou);
        });
    });

    public static void Ler()
    {
        string f = Path.Combine(Plugin.Pasta, "escalacao-painel.txt");
        if (!File.Exists(f)) return;
        var l = File.ReadAllLines(f, Encoding.UTF8);
        var cab = l[0].Split('\t'); Jogo = cab[0]; Data = cab.Length > 1 ? cab[1] : "?"; Jovens = cab.Length > 2 ? cab[2] : "?"; DataSave = cab.Length > 4 ? cab[4] : Data; Frase = cab.Length > 5 ? cab[5] : ""; SaveLido = cab.Length > 3 && long.TryParse(cab[3], out var ms) ? ms : 0;
        Lista.Clear();
        foreach (var c in l.Skip(1).Select(x => x.Split('\t')).Where(c => c.Length >= 10))
            Lista.Add(new Linha(c[0], c[2], c[3], c[4], c[5], c[6], c[7], c[8], long.TryParse(c[9], out var id) ? id : 0));
    }

    // Formato visto no jogo em 25/12/2026 (EspiaoTatica), ao escolher um jogador na setinha ao lado do nome.
    const uint EventoEscolher = 826434931u, EventoAnular = 118u;
    const uint COpcao = 1886680684u, CEscolha = 1903577654u, CPessoa = 1886157170u, CIndiceAtual = 1635149634u, CNumero = 1883858041u, CLugar = 1414752632u;
    const uint CampoIdPessoa = 1685218662u;
    const int PorJogador = 2;

    const float Espaco = 0.12f;      // entre duas trocas seguidas: se chegarem no mesmo instante o jogo pode aceitar só a primeira
    static int feitasNoBanco;
    static int enviadas, pedidos;   // confirmadas no lugar certo; todas as que saíram (para o DESFAZER)
    static Dictionary<int, long> original;
    public static bool PodeDesfazer => pedidos > 0;

    internal static void Enviar(TypedValue tatica, uint evento, TypedValue dado)
        => GameSubsystems.Get<GameInteropSubsystem>().SendEvent(evento, tatica.Get().TryCast<InteropReference>(), dado);

    internal static void Por(TypedValue tatica, int lugar, TypedValue pessoa, long id, int indiceAtual)
    {
        var quem = new Record();
        quem[CPessoa] = pessoa;
        quem[CIndiceAtual] = TypedValue.Create(indiceAtual);
        quem[CNumero] = TypedValue.Create((int)(id & 0xFFFFFF));
        quem[CLugar] = TypedValue.Create(lugar);   // dentro da escolha: fora dela o jogo assume o lugar 0 (erro da v1.13.0)
        var r = new Record();
        r[COpcao] = TypedValue.Create(PorJogador);
        r[CEscolha] = TypedValue.Create<Record>(quem);
        Enviar(tatica, EventoEscolher, TypedValue.Create<Record>(r));
    }

    static string Nome(long id) => Lista.FirstOrDefault(x => x.Id == id)?.Nome ?? id.ToString();

    /// Põe na tática o onze sugerido, um lugar de cada vez, e confirma cada um lendo a tática outra vez. Para no primeiro que falhar.
    public static void Aplicar(Action<string> passo, Action<string> fim)
    {
        var onze = Lista.Where(x => x.Tipo == "ONZE").ToList();
        if (onze.Count != 11 || onze.Any(x => x.Id == 0) || onze.Select(x => x.Id).Distinct().Count() != 11) { fim("Onze: a sugestão está incompleta, não mexi na equipa."); return; }
        Semana.LerHoje(d =>
        {
            if (d == null || d.Value.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) != Data)
            { fim($"Onze: o save é de {Data} e o jogo vai em {d:dd/MM/yyyy}. Grava o jogo e clica outra vez. Não mexi na equipa."); return; }
            Leitor.Equipes(l =>
            {
                var eq = l.FirstOrDefault(x => x.Principal);
                if (eq == null) { fim("Onze: sem equipa principal."); return; }
                string e = NovoEscopo();
                for (int i = 0; i < l.Count; i++) Segurar($"{e}.T{i}.team", l[i].Ref);
                var cam = l.Select((_, i) => $"{e}.T{i}.team.PlayersAvailableForTraining").ToList();
                LerTodos(cam, v =>
                {
                    var pessoas = new Dictionary<long, TypedValue>();
                    foreach (var p in cam.SelectMany(c => Linhas(Pegar(v, c)))) if (RefCampo(p, CampoIdPessoa) is long n) pessoas[n] = p;
                    Tatica.Selecao(eq, 11, (tatica, sel) =>
                    {
                        foreach (var x in sel) pessoas[x.Id] = x.Pessoa;
                        var agora = sel.ToDictionary(x => x.Indice, x => x.Id);
                        Plugin.Log.LogInfo("[Treino] onze antes: " + string.Join(", ", sel.Select(x => $"{x.Indice}={x.Id}@{x.Posicao}")));
                        if (tatica == null || agora.Count + Tatica.Vazios < LugaresRegra.Minimo) { fim("Onze: não consegui ler os 11 lugares da tática, não mexi na equipa. Abre o ecrã da tática e tenta outra vez."); return; }
                        // v1.28.0: lugar vazio = 0 (quem lá estava saiu do clube); a posição dele vem da última leitura completa
                        var posicoes = sel.ToDictionary(x => x.Indice, x => x.Posicao);
                        foreach (var (i, com, _) in LugaresRegra.DoFicheiro(Path.Combine(Plugin.Pasta, "escalacao-lugares.txt"))) posicoes.TryAdd(i, com);
                        if (Enumerable.Range(0, 11).Any(i => !posicoes.ContainsKey(i))) { fim("Onze: há lugares vazios e não sei que posição são. Preenche-os à mão e clica outra vez."); return; }
                        LugaresRegra.Cheio(agora);
                        var errado = Enumerable.Range(0, 11).Where(i => !LugaresRegra.MesmoLugar(onze[i].Lugar, Tatica.SoLugar(posicoes[i]))).ToList();
                        if (errado.Count > 0) { fim("Onze: a tática do jogo não é a do save (" + string.Join(", ", errado.Select(i => onze[i].Lugar)) + "). Grava e clica outra vez. Não mexi na equipa."); return; }
                        var falta = onze.Where(x => !pessoas.ContainsKey(x.Id)).ToList();
                        if (falta.Count > 0) { fim("Onze: não encontrei no jogo " + string.Join(", ", falta.Select(x => x.Nome)) + ". Não mexi na equipa."); return; }
                        original = Enumerable.Range(0, 11).ToDictionary(i => i, i => agora[i]); enviadas = pedidos = feitasNoBanco = 0;
                        Rajada(0);

                        // v1.24.0: manda todas as trocas seguidas e só depois confere. O que não ficar é acertado uma a uma por Lugar_, como antes.
                        void Rajada(int k)
                        {
                            while (k < 11 && agora[k] == onze[k].Id) k++;
                            if (k == 11) { Conferir(0); return; }
                            passo($"Onze: a pôr {onze[k].Nome} ({k + 1} de 11)...");
                            int onde = agora.Where(x => x.Value == onze[k].Id).Select(x => x.Key).DefaultIfEmpty(-1).First();
                            try { pedidos++; Por(tatica, k, pessoas[onze[k].Id], onze[k].Id, onde); }
                            catch (Exception ex) { Plugin.Log.LogError("[Treino] onze: " + ex); fim("Onze: o jogo recusou o pedido. " + Feitas()); return; }
                            if (onde >= 0) agora[onde] = agora[k];
                            agora[k] = onze[k].Id;
                            Depois(Espaco, () => Rajada(k + 1));
                        }
                        void Conferir(int vez) => Depois(0.2f, () => Tatica.Selecao(eq, 11, (_, s2) =>
                        {
                            var novo = s2.ToDictionary(x => x.Indice, x => x.Id);
                            int certos = Enumerable.Range(0, 11).Count(i => novo.TryGetValue(i, out var q) && q == onze[i].Id);
                            if (certos < 11 && vez < 2) { Conferir(vez + 1); return; }
                            if (novo.Count + Tatica.Vazios < LugaresRegra.Minimo) { fim("Onze: não consegui reler a tática. " + Feitas()); return; }
                            Plugin.Log.LogInfo($"[Treino] onze seguido: {pedidos} trocas, {certos} de 11 lugares certos");
                            LugaresRegra.Cheio(novo); agora = novo; enviadas = pedidos; Lugar_(0);
                        }));
                        void Lugar_(int k)
                        {
                            while (k < 11 && agora[k] == onze[k].Id) k++;
                            if (k == 11) { PorBanco(); return; }
                            passo($"Onze: a pôr {onze[k].Nome} ({k + 1} de 11)...");
                            int onde = agora.Where(x => x.Value == onze[k].Id).Select(x => x.Key).DefaultIfEmpty(-1).First();
                            try { pedidos++; Por(tatica, k, pessoas[onze[k].Id], onze[k].Id, onde); }
                            catch (Exception ex) { Plugin.Log.LogError("[Treino] onze: " + ex); fim("Onze: o jogo recusou o pedido. " + Feitas()); return; }
                            Confirmar(k, 0);
                        }
                        // banco: a mesma ordem, lugares 11 em diante (visto no jogo). Só com o banco lido e confirmado a cada passo.
                        void PorBanco()
                        {
                            int doOnze = enviadas;
                            string onzeOk = doOnze == 0 ? "ONZE NA TÁTICA (já era o sugerido)" : $"ONZE NA TÁTICA: {doOnze} mudanças, 11 lugares confirmados";
                            var alvo = Lista.Where(x => x.Tipo == "BANCO" && x.Id != 0 && pessoas.ContainsKey(x.Id)).ToList();
                            var titulares = Enumerable.Range(0, 11).ToDictionary(i => i, i => onze[i].Id);
                            int quantos = 11 + 15;
                            passo("Onze pronto, a tratar do banco...");
                            Tatica.Banco(tatica, titulares, quantos, b =>
                            {
                                if (b == null) { fim(onzeOk + ". Não consegui ler o banco, por isso não lhe mexi: confere-o tu."); return; }
                                int lugares = alvo.Count;      // a sugestão já vem com os lugares que a convocatória tem
                                // v1.24.0: também o banco vai todo seguido; Suplente confere e acerta o que faltar
                                var quer = alvo.Take(lugares).ToList(); var ids = quer.Select(x => x.Id).ToHashSet();
                                var entram = quer.Where(x => !b.ContainsValue(x.Id)).ToList(); var saem = LugaresRegra.Destinos(b, ids, lugares);
                                int nb = Math.Min(entram.Count, saem.Count);
                                if (nb == 0) { Suplente(0, b); return; }
                                BancoSeguido(0);
                                void BancoSeguido(int i)
                                {
                                    if (i == nb) { Depois(0.2f, () => Reler(0)); return; }
                                    passo($"Banco: a pôr {entram[i].Nome}...");
                                    try { pedidos++; Por(tatica, saem[i], pessoas[entram[i].Id], entram[i].Id, -1); }
                                    catch (Exception ex) { Plugin.Log.LogError("[Treino] banco: " + ex); fim(onzeOk + ". O jogo recusou uma troca no banco: confere-o."); return; }
                                    Depois(Espaco, () => BancoSeguido(i + 1));
                                }
                                void Reler(int vez) => Tatica.Banco(tatica, titulares, quantos, n =>
                                {
                                    int certos = n == null ? 0 : quer.Count(x => n.ContainsValue(x.Id));
                                    if (certos < lugares && vez < 2) { Depois(0.25f, () => Reler(vez + 1)); return; }
                                    if (n == null) { fim(onzeOk + ". Não consegui reler o banco: confere o onze e o banco, ou carrega em DESFAZER ONZE."); return; }
                                    Plugin.Log.LogInfo($"[Treino] banco seguido: {nb} trocas, {certos} de {lugares} certos");
                                    feitasNoBanco = nb; enviadas = pedidos; Suplente(0, n);
                                });

                                void Suplente(int i, Dictionary<int, long> tem)
                                {
                                    var querem = alvo.Take(lugares).Select(x => x.Id).ToHashSet();
                                    // quem já está no banco fica onde está; só entram os que faltam, no lugar de quem sobra
                                    var falta = alvo.Take(lugares).FirstOrDefault(x => !tem.ContainsValue(x.Id));
                                    var sai = LugaresRegra.Destinos(tem, querem, lugares).DefaultIfEmpty(-1).First();
                                    if (falta == null || sai < 0) { fim($"{onzeOk}. BANCO: {i + feitasNoBanco} mudanças, {lugares} lugares confirmados."); return; }
                                    if (i >= 15) { fim(onzeOk + ". O banco não ficou como queria: confere-o."); return; }
                                    passo($"Banco: a pôr {falta.Nome}...");
                                    try { pedidos++; Por(tatica, sai, pessoas[falta.Id], falta.Id, -1); }
                                    catch (Exception ex) { Plugin.Log.LogError("[Treino] banco: " + ex); fim(onzeOk + ". O jogo recusou uma troca no banco: confere-o."); return; }
                                    Ver(0);
                                    void Ver(int vez) => Depois(0.25f, () => Tatica.Banco(tatica, titulares, quantos, n =>
                                    {
                                        if (n != null && n.TryGetValue(sai, out var q) && q == falta.Id) { enviadas++; Suplente(i + 1, n); return; }
                                        if (vez < 2) { Ver(vez + 1); return; }
                                        // a prova pode ter menos lugares do que a sugestão: lugar que estava vazio e continua vazio não é avaria
                                        if (n != null && !tem.ContainsKey(sai) && !n.ContainsKey(sai)) { fim($"{onzeOk}. BANCO: {i + feitasNoBanco} mudanças, {n.Keys.Count(x => x > 10)} lugares confirmados; o jogo não aceitou mais ninguém."); return; }
                                        Plugin.Log.LogWarning($"[Treino] banco parou em {sai}: " + (n == null ? "onze diferente ou ilegível" : string.Join(", ", n.Select(x => $"{x.Key}={x.Value}"))));
                                        fim($"{onzeOk}. O banco parou em {falta.Nome} (S{sai - 10}): confere o onze e o banco, ou carrega em DESFAZER ONZE.");
                                    }));
                                }
                            });
                        }
                        void Confirmar(int k, int vez) => Depois(0.2f, () => Tatica.Selecao(eq, 11, (_, s2) =>
                        {
                            var novo = s2.ToDictionary(x => x.Indice, x => x.Id);
                            if (novo.TryGetValue(k, out var q) && q == onze[k].Id) { enviadas++; LugaresRegra.Cheio(novo); agora = novo; Lugar_(k + 1); return; }
                            else if (vez < 2) { Confirmar(k, vez + 1); return; }
                            Plugin.Log.LogWarning("[Treino] onze parou: " + string.Join(", ", s2.Select(x => $"{x.Indice}={x.Id}")));
                            fim($"Onze: o jogo não pôs {onze[k].Nome} em {onze[k].Lugar}. " + Feitas());
                        }));
                        string Feitas() => "Carrega em DESFAZER ONZE para voltar à equipa de antes.";
                    });
                });
            });
        });
    }

    /// Usa o Anular do próprio jogo, uma vez por mudança feita, e confirma que o onze voltou ao que era.
    public static void Desfazer(Action<string> fim)
    {
        if (pedidos == 0) { fim("Não há mudanças minhas para desfazer."); return; }
        Leitor.Equipes(l =>
        {
            var eq = l.FirstOrDefault(x => x.Principal);
            if (eq == null) { fim("Onze: sem equipa principal."); return; }
            Tatica.Referencia(eq, t =>
            {
                if (t == null) { fim("Onze: o jogo não entregou a tática."); return; }
                // o banco não se vê no onze, por isso anulo primeiro tudo o que confirmei; só depois, se o onze ainda não for o de antes, os pedidos por confirmar
                int certas = enviadas, extra = pedidos - enviadas; pedidos = enviadas = 0;
                Um();
                void Um()
                {
                    if (certas-- > 0) { Anular(); Depois(0.3f, Um); return; }
                    Tatica.Selecao(eq, 11, (_, s) =>
                    {
                        if (original != null && original.All(o => o.Value == 0 ? s.All(x => x.Indice != o.Key) : s.Any(x => x.Indice == o.Key && x.Id == o.Value))) { fim("Desfeito: o onze voltou ao que era."); return; }
                        if (extra-- <= 0) { fim("Desfiz as minhas mudanças, mas o onze não ficou igual ao de antes. Confere no ecrã da tática."); return; }
                        Anular(); Depois(0.3f, Um);
                    });
                }
                void Anular() { try { Enviar(t, EventoAnular, TypedValue.Create(true)); } catch (Exception e) { Plugin.Log.LogError("[Treino] desfazer: " + e); } }
            });
        });
    }
}
