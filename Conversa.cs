using System;
using System.Collections.Generic;
using System.Linq;
using FM.UI;
using SI.Bindable;
using SI.Core;
using UnityEngine;
using static TreinoVaz.Dados;

namespace TreinoVaz;

internal enum TipoConversa { Nenhuma, ElogiarEvolucao, ElogiarNota, CriticarNota, CriticarEvolucao, TreinarComMaisVelhos }

/// Elogiar/criticar o treino: decide pela nota de treino e pelo relatório de evolução,
/// e conduz a conversa no jogo escolhendo sempre respostas calmas.
internal static class Conversa
{
    public const int AcaoElogiar = 1800548932;
    public const int AcaoCriticar = 544892514;
    static readonly long[] Calmas = { 1699, 1320, 1700, 1805, 1300 };
    static readonly long[] NuncaEscolher = { 1686, 1310, 1311, 1314, 1702, 1703, 1741, 1750, 1751, 1250, 1251 };

    public static bool Elogio(TipoConversa t) => t == TipoConversa.ElogiarEvolucao || t == TipoConversa.ElogiarNota || t == TipoConversa.TreinarComMaisVelhos;

    static long Resposta(TipoConversa t) => t switch
    {
        TipoConversa.ElogiarEvolucao => 1751, TipoConversa.ElogiarNota => 1750,
        TipoConversa.CriticarNota => 1250, TipoConversa.CriticarEvolucao => 1251, _ => 0,
    };

    // ---------------- regra ----------------
    public static (TipoConversa Tipo, string Motivo) Decidir(Jogador j, Config c)
    {
        if (!c.Conversas) return (TipoConversa.Nenhuma, "");
        if (j.ConversaElogio == null || j.ConversaCritica == null) return (TipoConversa.Nenhuma, "jogo não oferece conversa agora" + (j.ConversaElogio == null ? " (elogio)" : "") + (j.ConversaCritica == null ? " (crítica)" : ""));
        if (!j.Nota.HasValue || j.Nota <= 0) return (TipoConversa.Nenhuma, "sem nota de treino");
        if (!j.RelatorioLido) return (TipoConversa.Nenhuma, "sem relatório de evolução");
        double nota = Math.Round(j.Nota.Value, 2);
        int sobe = j.Subiram.Count, desce = j.Desceram.Count;
        bool evoluiu = sobe >= c.SubidasParaElogio && sobe > desce;
        bool caiu = c.CriticarEvolucao && desce >= c.QuedasParaCritica && desce > sobe;
        bool notaBoa = nota >= c.ElogiarAPartir;
        string ev = $"nota {nota:0.00}, subiu {sobe}" + (sobe > 0 ? $" ({string.Join(", ", j.Subiram)})" : "") + $", caiu {desce}" + (desce > 0 ? $" ({string.Join(", ", j.Desceram)})" : "");
        if (notaBoa || nota <= c.CriticarAte)
        {
            double alem = Math.Abs(nota - (notaBoa ? c.ElogiarAPartir : c.CriticarAte)) / (notaBoa ? c.ElogiarAPartir : c.CriticarAte);
            if (evoluiu && Math.Abs(sobe - c.SubidasParaElogio) / (double)c.SubidasParaElogio > alem) return (TipoConversa.ElogiarEvolucao, ev);
            if (caiu && Math.Abs(desce - c.QuedasParaCritica) / (double)c.QuedasParaCritica > alem) return (TipoConversa.CriticarEvolucao, ev);
            return (notaBoa ? TipoConversa.ElogiarNota : TipoConversa.CriticarNota, ev);
        }
        if (evoluiu) return (TipoConversa.ElogiarEvolucao, ev);
        if (caiu) return (TipoConversa.CriticarEvolucao, ev);
        return (TipoConversa.Nenhuma, ev);
    }

    public static string Nome(TipoConversa t) => t switch
    {
        TipoConversa.ElogiarEvolucao => "ELOGIAR evolução", TipoConversa.ElogiarNota => "ELOGIAR treino",
        TipoConversa.CriticarNota => "CRITICAR treino", TipoConversa.CriticarEvolucao => "CRITICAR evolução",
        TipoConversa.TreinarComMaisVelhos => "TREINAR COM A EQUIPA PRINCIPAL", _ => "",
    };

    /// Todas as conversas que o jogo oferece neste menu (itens não desativados). O primeiro item nem
    /// sempre é o elogio/crítica do treino (no Sub-20 aparecem contrato, treinar com os mais velhos...),
    /// por isso o executor experimenta uma a uma até achar a opção certa.
    public static List<TypedValue> Oferecidas(TypedValue itens)
    {
        var l = new List<TypedValue>();
        foreach (var item in Registros(itens))
        {
            if (Verdade(CampoN(item, "Disabled"))) continue;
            var dados = ComoRegistro(CampoN(item, "ActionData"));
            if (dados == null) continue;
            var e = dados.GetEnumerator();
            while (e.MoveNext())
                if (CampoN(ComoRegistro(e.Current.Value), "ConversationInteractionTopic") != null) { l.Add(TypedValue.CreateCopyFrom(e.Current.Value)); break; }
        }
        return l;
    }

    /// Respostas aceitáveis, pela ordem de preferência.
    static long[] Aceitaveis(TipoConversa t) => t switch
    {
        TipoConversa.ElogiarEvolucao => new long[] { 1751, 1750 },
        TipoConversa.ElogiarNota => new long[] { 1750, 1751 },
        TipoConversa.CriticarNota => new long[] { 1250, 1251 },
        TipoConversa.CriticarEvolucao => new long[] { 1251, 1250 },
        TipoConversa.TreinarComMaisVelhos => new long[] { 1012, 1751, 1750 },   // se a promoção não vier, elogia
        _ => new long[0],
    };

    // ---------------- execução ----------------
    sealed class Tarefa
    {
        public Jogador J; public TipoConversa Tipo; public string Caminho;
        public SpeakToReference Fala; public Record Npc;
        public string Antes, Ultimo; public float RespondeuEm; public int Passos;
        public List<long> Respostas = new(); public bool Fim;
        public int Tentativa; public List<string> Vistas = new();
        public float MudouEm; public bool Repetida;
    }

    static readonly Queue<Tarefa> fila = new();
    static Action<string> aoTerminarCada;
    static Action aoAcabar;
    static TypedValue humano;
    static int conversas;

    public static void Rodar(TypedValue human, List<(Jogador J, TipoConversa T)> plano, Action<string> cada, Action fim)
    {
        humano = human; fila.Clear(); aoTerminarCada = cada; aoAcabar = fim;
        foreach (var (j, t) in plano) fila.Enqueue(new Tarefa { J = j, Tipo = t });
        Proxima();
    }

    static void Proxima()
    {
        if (fila.Count == 0) { aoAcabar?.Invoke(); return; }
        Abrir(fila.Dequeue());
    }

    static void Abrir(Tarefa t)
    {
        var candidatas = Elogio(t.Tipo) ? t.J.ConversasElogio : t.J.ConversasCritica;
        if (t.Tentativa >= candidatas.Count) { Terminar(t, "nenhuma conversa oferecida tinha a opção (" + string.Join(" | ", t.Vistas) + ")"); return; }
        var conv = candidatas[t.Tentativa];
        string c = $"{Prefixo}C{++conversas}";
        try
        {
            Segurar(c + ".P", t.J.Pessoa, 60f);
            Segurar(c + ".Human", humano, 60f);
            Segurar(c + ".potentialconversation", conv, 60f);
            t.Caminho = c + ".P.ConversationEditSession.SpeakTo";
            // mantém a sessão de conversa viva enquanto falamos
            Escutar(t.Caminho, _ => { }, 30f);
            Escutar(t.Caminho + ".Actions.PrimaryNpcWithActions", _ => { }, 30f);
            Ler(t, (fala, npc) =>
            {
                if (fala == null || npc == null)
                {
                    // v1.31.0: ainda não se disse nada, por isso repetir é seguro; antes desistia logo deste jogador
                    if (!t.Repetida) { t.Repetida = true; Depois(0.6f, () => Abrir(t)); return; }
                    Terminar(t, "não abriu a conversa"); return;
                }
                Record r = null;
                foreach (var v in Aceitaveis(t.Tipo)) { r ??= ComValor(npc, v); }
                if (r == null)
                {
                    // conversa errada: sai e experimenta a próxima oferecida
                    t.Vistas.Add(Opcoes(npc));
                    Sair(fala, npc);
                    t.Tentativa++;
                    Depois(0.6f, () => Abrir(t));
                    return;
                }
                Responder(t, fala, npc, r);
            });
        }
        catch (Exception e) { Terminar(t, "erro " + e.Message); }
    }

    static void Ler(Tarefa t, Action<SpeakToReference, Record> entao)
    {
        LerTodos(new[] { t.Caminho, t.Caminho + ".Actions.PrimaryNpcWithActions" }, v =>
        {
            if (t.Fim) return;
            try
            {
                var fala = Pegar(v, t.Caminho)?.Get()?.TryCast<SpeakToReference>();
                var npc = ComoRegistro(Pegar(v, t.Caminho + ".Actions.PrimaryNpcWithActions"));
                if (fala != null && npc != null) { t.Fala = fala; t.Npc = npc; }
                entao(fala, npc);
            }
            catch (Exception e) { Terminar(t, "erro " + e.Message); }
        }, 1.5f);
    }

    // v1.31.0: olha mais vezes e passa logo ao seguinte. As garantias são as mesmas: 0,3 s no mínimo e a resposta parada há 0,1 s
    const float Espreitar = 0.05f, Parada = 0.1f;

    static void Responder(Tarefa t, SpeakToReference fala, Record npc, Record resposta)
    {
        t.Antes = t.Ultimo = Estado(npc);
        t.RespondeuEm = t.MudouEm = Time.unscaledTime;
        Enviar(fala, npc, resposta);
        Depois(Espreitar, () => Seguir(t));
    }

    static void Seguir(Tarefa t)
    {
        Ler(t, (fala, npc) =>
        {
            if (fala == null || npc == null) { Terminar(t, "conversa sumiu"); return; }
            string agora = Estado(npc);
            float esperou = Time.unscaledTime - t.RespondeuEm;
            if (agora != t.Ultimo) t.MudouEm = Time.unscaledTime;
            bool pronto = esperou >= 1.8f || (agora != t.Antes && esperou >= 0.3f && Time.unscaledTime - t.MudouEm >= Parada);
            t.Ultimo = agora;
            if (!pronto) { Depois(Espreitar, () => Seguir(t)); return; }
            if (agora == t.Antes || ++t.Passos > 6) { Sair(fala, npc); Terminar(t, "não terminou"); return; }
            var opcoes = Respostas(npc).ToList();
            if (opcoes.Count == 0)
            {
                var corpo = ComoRegistro(CampoN(npc, "NpcBodyLanguage"));
                string humor = LimparNome(Texto(CampoN(corpo, "InteractionBodyLanguageString")));
                string fala2 = UltimaFala(npc);
                Sair(fala, npc);
                Terminar(t, null, $"\"{fala2}\"" + (string.IsNullOrEmpty(humor) ? "" : $" — {humor}"));
                return;
            }
            var valores = opcoes.Select(o => Numero(CampoN(o, "ActionResponseValue"))).OfType<long>().ToList();
            long? escolha = Calmas.Where(valores.Contains).Select(x => (long?)x).FirstOrDefault()
                            ?? valores.Where(x => Array.IndexOf(NuncaEscolher, x) < 0).Select(x => (long?)x).DefaultIfEmpty(null).Min();
            if (!escolha.HasValue) { Sair(fala, npc); Terminar(t, "sem resposta segura: " + Opcoes(npc)); return; }
            t.Respostas.Add(escolha.Value);
            Responder(t, fala, npc, ComValor(npc, escolha.Value));
        });
    }

    static void Terminar(Tarefa t, string problema, string reacao = null)
    {
        if (t.Fim) return;
        t.Fim = true;
        string linha = $"  {t.J.Nome}: {Nome(t.Tipo)} → " + (problema == null ? "feito " + reacao : "NÃO FEITO (" + problema + ")");
        Plugin.Log.LogInfo("[Treino] " + linha.Trim());
        Falhas.Tentar("anotar o resultado de uma conversa", () => aoTerminarCada?.Invoke(linha));
        Depois(Espreitar, Proxima);
    }

    // ---------------- ajudantes ----------------
    static IEnumerable<Record> Respostas(Record npc)
    {
        foreach (var item in Registros(CampoN(ComoRegistro(CampoN(npc, "Actions")), "AllActions")))
        {
            if (!Verdade(CampoN(item, "IsHeader"))) { yield return item; continue; }
            foreach (var sub in Registros(CampoN(item, "SubmenuActionsList"))) yield return sub;
        }
    }

    static Record ComValor(Record npc, long v) => Respostas(npc).FirstOrDefault(r => Numero(CampoN(r, "ActionResponseValue")) == v);

    static Record Saida(Record npc) => Registros(CampoN(ComoRegistro(CampoN(npc, "Actions")), "ExitActions")).FirstOrDefault(r => Verdade(CampoN(r, "IsExitButton")));

    static void Sair(SpeakToReference fala, Record npc)
    {
        try { var s = Saida(npc); if (s != null) Enviar(fala, npc, s); }
        catch (Exception e) { Plugin.Log.LogWarning("[Treino] sair da conversa: " + e.Message); }
    }

    static string Estado(Record npc) =>
        string.Join("|", Registros(CampoN(npc, "SpeechBubbleHistory")).Select(b => Texto(CampoN(b, "DisplayString"))))
        + "#" + string.Join(",", Respostas(npc).Select(a => Numero(CampoN(a, "ActionResponseValue")))) + "#" + (Saida(npc) != null);

    static string UltimaFala(Record npc) =>
        LimparNome(Registros(CampoN(npc, "SpeechBubbleHistory")).Select(b => Texto(CampoN(b, "DisplayString"))).LastOrDefault(x => !string.IsNullOrEmpty(x)));

    static string Opcoes(Record npc) =>
        string.Join(", ", Respostas(npc).Select(a => $"{Numero(CampoN(a, "ActionResponseValue"))} \"{LimparNome(Texto(CampoN(a, "ActionTitle")))}\""));

    static T Como<T>(TypedValue v) where T : Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase
        => v == null || v.IsNull ? null : v.Get()?.TryCast<T>();

    static void Enviar(SpeakToReference fala, Record npc, Record acao)
    {
        var ev = EventBase<SpeakToActionEvent>.GetPooled();
        ev.NPC = Como<PersonReference>(CampoN(npc, "NPC"));
        ev.SpeakTo = fala;
        ev.Event = (uint)(Numero(CampoN(acao, "Event")) ?? 0);
        ev.RejectConfirmationEvent = (uint)(Numero(CampoN(acao, "RejectConfirmationEvent")) ?? 0);
        var rv = CampoN(acao, "ActionResponseValue");
        ev.ResponseValue = rv == null ? null : TypedValue.CreateCopyFrom(rv);
        ev.ResponseId = (int)(Numero(CampoN(acao, "ActionResponseId")) ?? -1);
        ev.ActionId = (uint)(Numero(CampoN(acao, "ActionId")) ?? 0);
        ev.ActionData = Como<DynamicReference>(CampoN(acao, "ActionData"));
        ev.ActionProps = Como<DynamicReference>(CampoN(acao, "ActionProps"));
        ev.ResponseActionId = (int)(Numero(CampoN(acao, "NewsAction")) ?? -1);
        ev.ResponseActionDataReferences = ComoLista(CampoN(acao, "ActionDataReferences"));
        ev.DynamicCardId = (int)(Numero(CampoN(acao, "DynamicCardId")) ?? -1);
        ev.IsExitButton = Verdade(CampoN(acao, "IsExitButton"));
        ev.IsContinueMatchFlowButton = Verdade(CampoN(acao, "IsContinueMatchFlowButton"));
        ev.ConfirmationStrings = Como<DynamicReference>(CampoN(acao, "ConfirmationDialogData"));
        ev.OkStrings = Como<DynamicReference>(CampoN(acao, "OKDialogData"));
        GameSubsystems.Get<EventSubsystem>().SendEvent(ev);
    }
}
