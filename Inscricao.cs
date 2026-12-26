using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.30.0: avisa antes de fechar o prazo quem está por inscrever nas provas. Só lê; não inscreve ninguém.
internal static class Inscricao
{
    const uint CId = 1685218662u, CNomeRegra = 1396073779u, CConta = 1882225270u, CTipoRegra = 1886680684u;
    const long RegraPlantel = 0, RegraTamanho = 4, RegraMinimo = 5;
    static readonly string[] Campos = { "SquadSelectionName", "IsWindowOpen", "DeadlineDate", "NextStartDate", "MaxSquadSize", "RegisteredPlayers", "RegisteredPlayersCount", "SquadSelectionRules" };
    static string chaveAntes = ""; static DateOnly? ultimo;

    /// fim(aviso, leu): aviso vazio = nada a dizer hoje. sempre = responde mesmo que já tenha avisado (comando "inscricao").
    public static void Ver(DateOnly hoje, bool sempre, Action<string, bool> fim) => Vivo.PorInscrever((leu, faltam) =>
    {
        if (!leu) { fim("", false); return; }
        if (faltam.Count == 0 && !sempre) { chaveAntes = ""; ultimo = null; fim("", true); return; }
        const string raiz = "Human.Team.SquadRegistrationComps";
        LerTodos(new[] { raiz }, v =>
        {
            var l = Linhas(Pegar(v, raiz)); string e = NovoEscopo();
            for (int i = 0; i < l.Count; i++) Segurar($"{e}.F{i}", l[i]);
            LerTodos(Enumerable.Range(0, l.Count).SelectMany(i => Campos.Select(c => $"{e}.F{i}.{c}")).ToList(), w =>
            {
                var folhas = new List<InscricaoRegra.Folha>();
                for (int i = 0; i < l.Count; i++)
                {
                    SI.Core.TypedValue C(string n) => Pegar(w, $"{e}.F{i}.{n}");
                    var ids = Linhas(C("RegisteredPlayers")).Select(x => RefCampo(x, CId)).Where(x => x.HasValue).Select(x => x.Value).ToList();
                    // a lista tem de bater com a contagem do jogo; se não, foi mal lida
                    if (Numero(C("RegisteredPlayersCount")) is not long n || n != ids.Count) { Plugin.Log.LogInfo($"[Treino] inscrição: folha {i} mal lida ({ids.Count} nomes)"); continue; }
                    folhas.Add(new(Texto(C("SquadSelectionName")) ?? "Prova", Verdade(C("IsWindowOpen")), Semana.Data(C("DeadlineDate")), Semana.Data(C("NextStartDate")), (int)(Numero(C("MaxSquadSize")) ?? 0), ids,
                        Linhas(C("SquadSelectionRules")).Where(x => Numero(Campo(x, CTipoRegra)) is not (RegraPlantel or RegraTamanho or RegraMinimo)).Select(x => (Texto(Campo(x, CNomeRegra)) ?? "?", Texto(Campo(x, CConta)) ?? "")).ToList()));
                }
                if (folhas.Count == 0 && l.Count > 0) { fim("", false); return; }
                string f = Path.Combine(Plugin.Pasta, "inscricao-valor.txt");
                var valores = InscricaoRegra.LerValores(File.Exists(f) ? File.ReadAllLines(f, Encoding.UTF8) : Array.Empty<string>());
                var textos = folhas.Select(x => (Folha: x, T: InscricaoRegra.Texto(x, faltam, valores, hoje))).Where(x => x.T.Length > 0).ToList();
                var s = new List<string> { $"INSCRIÇÕES, {hoje:dd/MM/yyyy}" };
                foreach (var x in folhas) s.Add($"{x.Prova}: {x.Inscritos.Count}/{x.Maximo}, prazo {x.Prazo:dd/MM/yyyy}, {(InscricaoRegra.DaTempo(x, hoje) ? "aberto" : $"fechado, reabre {x.Reabre:dd/MM/yyyy}")}; " + string.Join("; ", x.Limites.Select(k => k.Nome + " " + k.Conta)));
                s.AddRange(faltam.Select(x => "Por inscrever: " + x.Nome)); s.AddRange(textos.Select(x => x.T));
                try { File.WriteAllLines(Path.Combine(Plugin.Pasta, "inscricao.txt"), s, new UTF8Encoding(false)); } catch (Exception ex) { Plugin.Log.LogWarning("[Treino] inscrição: " + ex.Message); }
                if (sempre) { fim(string.Join("  |  ", s), true); return; }
                string chave = string.Join(",", textos.Select(x => x.Folha.Prova + InscricaoRegra.DaTempo(x.Folha, hoje))) + ":" + string.Join(",", faltam.Select(x => x.Id).OrderBy(x => x)); if (textos.Count == 0) chave = "";
                var prazo = textos.Where(x => InscricaoRegra.DaTempo(x.Folha, hoje)).Select(x => x.Folha.Prazo).Min();
                if (!InscricaoRegra.Avisar(chave, chaveAntes, hoje, ultimo, prazo)) { chaveAntes = chave; fim("", true); return; }
                chaveAntes = chave; ultimo = hoje; fim(string.Join(" ", textos.Select(x => x.T)), true);
            });
        });
    });
}
