using System;
using System.Collections.Generic;
using System.Linq;
using SI.Core;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// Um dos 11 lugares da tática ativa: quem joga, onde, e a função com e sem bola.
internal sealed class Lugar
{
    public int Indice;
    public long PessoaId, Posicao, PosicaoSemBola;
    public string FuncaoComBola, FuncaoSemBola;
}

internal static class Tatica
{
    const uint CampoJogadorNoLugar = 1885696627u;
    const uint CampoPosicao = 1349481321u;
    const uint CampoEscolhido = 1936487524u;
    const uint CampoNomeFuncao = 909713440u;
    const uint CampoIdPessoa = 1685218662u;

    public static void Lugares(Equipe eq, Action<List<Lugar>, string> pronto)
    {
        string e = NovoEscopo();
        LerTodos(new[] { "Human", "Human.Team.IsFirstTeam" }, topo =>
        {
        // o jogo só entrega a tática com "Human" e "Boolean/InPossession" segurados no escopo
        Segurar(e + ".Human", Pegar(topo, "Human"));
        Segurar(e + ".Boolean", Pegar(topo, "Human.Team.IsFirstTeam"));
        Segurar(e + ".InPossession", Pegar(topo, "Human.Team.IsFirstTeam"));
        Segurar(e + ".team", eq.Ref);
        LerTodos(new[] { e + ".team.Tactic" }, achado =>
        {
            var tatica = Pegar(achado, e + ".team.Tactic");
            if (tatica == null) { pronto(new List<Lugar>(), "sem tática"); return; }
            var caminhos = new List<string> { e + ".T.TacticSlot1Name", e + ".T.TacticSlot2Name", e + ".T.TacticSlot3Name", e + ".T.PrimaryTrainingTacticSlotIndex" };
            Segurar(e + ".T", tatica);
            foreach (bool comBola in new[] { true, false })
                for (int k = 0; k < 11; k++)
                {
                    string sl = Slot(e, comBola, k);
                    Segurar(sl + ".TeamSelectionIndex", TypedValue.Create(k));
                    Segurar(sl + ".teamselectionindex", TypedValue.Create(k));
                    Segurar(sl + ".InPossession", TypedValue.Create(comBola));
                    Segurar(sl + ".inpossession", TypedValue.Create(comBola));
                    Segurar(sl + ".T", tatica);
                    caminhos.Add(sl + ".T.PositionFromTeamSelectionIndex");
                    caminhos.Add(sl + ".T.AvailableRolesDropdown");
                }
            LerTodos(caminhos, v =>
            {
                var lista = new List<Lugar>();
                for (int k = 0; k < 11; k++)
                {
                    var pos = Pegar(v, Slot(e, true, k) + ".T.PositionFromTeamSelectionIndex");
                    long? pessoa = RefCampo(Campo(pos, CampoJogadorNoLugar), CampoIdPessoa);
                    long onde = Numero(Campo(pos, CampoPosicao)) ?? 0;
                    if (!pessoa.HasValue && SoLugar(onde) == 0) continue;      // v1.32.0: um lugar sem jogador conta, desde que o jogo diga a posição
                    var posOut = Pegar(v, Slot(e, false, k) + ".T.PositionFromTeamSelectionIndex");
                    lista.Add(new Lugar
                    {
                        Indice = k,
                        PessoaId = Math.Max(pessoa ?? 0, 0),
                        Posicao = onde,
                        PosicaoSemBola = Numero(Campo(posOut, CampoPosicao)) ?? 0,
                        FuncaoComBola = Escolhida(Pegar(v, Slot(e, true, k) + ".T.AvailableRolesDropdown")),
                        FuncaoSemBola = Escolhida(Pegar(v, Slot(e, false, k) + ".T.AvailableRolesDropdown")),
                    });
                }
                int slot = (int)(Numero(Pegar(v, e + ".T.PrimaryTrainingTacticSlotIndex")) ?? -1);
                string nomes = string.Join(" / ", new[] { 1, 2, 3 }.Select(i => LimparNome(Texto(Pegar(v, $"{e}.T.TacticSlot{i}Name"))) ?? "-"));
                // v1.4.0 (constantes do motor, generated_training_contribution): 1 tática = 100% do treino tático;
                // 2 táticas = 80% principal / 20%; 3 = 80/10/10. Mais táticas = a que joga aprende mais devagar.
                int n = new[] { 1, 2, 3 }.Count(i => !string.IsNullOrWhiteSpace(LimparNome(Texto(Pegar(v, $"{e}.T.TacticSlot{i}Name")))));
                string aviso = n >= 2 ? $" — ATENÇÃO: {n} táticas no plantel: o treino tático vai {(n == 2 ? "80%/20%" : "80%/10%/10%")}; confirme que a principal treinada (slot {slot + 1}) é a que joga" : "";
                pronto(lista, $"slots: {nomes}; treinada = slot {slot + 1}{aviso}");
            });
        });
        });
    }

    static string leituraDoBanco;     // o caminho que respondeu certo; fica para as leituras seguintes

    /// Quem está em cada lugar, banco incluído. O jogo não documenta como se lê o banco: experimento os nomes conhecidos e só aceito
    /// o que devolver exatamente o onze que já sei nos lugares 0 a 10. Se nenhum servir, devolve null e ninguém mexe no banco.
    public static void Banco(TypedValue tatica, Dictionary<int, long> onze, int quantos, Action<Dictionary<int, long>> pronto)
    {
        var nomes = leituraDoBanco != null ? new[] { leituraDoBanco } : new[] { "PlayerFromTeamSelectionIndex", "TacticsTeamSelectionReferenceFromTeamSelectionIndex", "TeamSelectionFromTeamSelectionIndex", "PersonFromTeamSelectionIndex" };
        string e = NovoEscopo();
        for (int k = 0; k < quantos; k++)
        {
            string sl = Slot(e, true, k);
            Segurar(sl + ".TeamSelectionIndex", TypedValue.Create(k)); Segurar(sl + ".teamselectionindex", TypedValue.Create(k));
            Segurar(sl + ".InPossession", TypedValue.Create(true)); Segurar(sl + ".inpossession", TypedValue.Create(true));
            Segurar(sl + ".T", tatica);
        }
        LerTodos(nomes.SelectMany(n => Enumerable.Range(0, quantos).Select(k => $"{Slot(e, true, k)}.T.{n}")).ToList(), v =>
        {
            foreach (var n in nomes)
            {
                var r = new Dictionary<int, long>();
                for (int k = 0; k < quantos; k++)
                {
                    var x = Pegar(v, $"{Slot(e, true, k)}.T.{n}");
                    long? id = RefCampo(x, CampoIdPessoa) ?? RefCampo(Campo(x, CampoJogadorNoLugar), CampoIdPessoa) ?? RefCampo(Campo(x, 1886157170u), CampoIdPessoa);
                    if (id is long i && i > 0) r[k] = i;
                }
                bool certo = LugaresRegra.BancoServe(onze.All(o => r.TryGetValue(o.Key, out var q) && q == o.Value), r.Keys.Any(k => k > 10), n == "PlayerFromTeamSelectionIndex");
                if (leituraDoBanco == null || !certo) Plugin.Log.LogInfo($"[Treino] banco por {n}: {(certo ? "certo" : "não serve")}, {r.Count} lidos; lugar 11 = {Descrever(Pegar(v, $"{Slot(e, true, 11)}.T.{n}"))}");
                if (certo) { leituraDoBanco = n; pronto(r); return; }
            }
            pronto(null);
        }, 2.5f);
    }

    /// v1.32.0: lugares do onze (0 a 10) que a última `Selecao` leu sem ninguém. Separa "a tática está vazia" de "a leitura falhou".
    public static int Vazios { get; private set; }

    /// Quem está em cada lugar da convocatória (0 a 10 = onze, 11 em diante = banco). Leve: não lê funções. Lugares vazios não vêm.
    public static void Selecao(Equipe eq, int quantos, Action<TypedValue, List<(int Indice, long Id, long Posicao, TypedValue Pessoa)>> pronto)
        => Referencia(eq, tatica => SelecaoDe(tatica, quantos, pronto));

    /// v1.35.0: a mesma leitura a partir de uma tática já conhecida (a da partida aberta não é a da equipa).
    public static void SelecaoDe(TypedValue tatica, int quantos, Action<TypedValue, List<(int Indice, long Id, long Posicao, TypedValue Pessoa)>> pronto)
        {
            var lista = new List<(int, long, long, TypedValue)>();
            if (tatica == null) { Vazios = 0; pronto(null, lista); return; }
            string e = NovoEscopo();
            for (int k = 0; k < quantos; k++)
            {
                string sl = Slot(e, true, k);
                Segurar(sl + ".TeamSelectionIndex", TypedValue.Create(k)); Segurar(sl + ".teamselectionindex", TypedValue.Create(k));
                Segurar(sl + ".InPossession", TypedValue.Create(true)); Segurar(sl + ".inpossession", TypedValue.Create(true));
                Segurar(sl + ".T", tatica);
            }
            LerTodos(Enumerable.Range(0, quantos).Select(k => Slot(e, true, k) + ".T.PositionFromTeamSelectionIndex").ToList(), v =>
            {
                int vazios = 0;
                for (int k = 0; k < quantos; k++)
                {
                    var pos = Pegar(v, Slot(e, true, k) + ".T.PositionFromTeamSelectionIndex");
                    var pessoa = Campo(pos, CampoJogadorNoLugar);
                    if (RefCampo(pessoa, CampoIdPessoa) is long id && id > 0) lista.Add((k, id, Numero(Campo(pos, CampoPosicao)) ?? 0, TypedValue.CreateCopyFrom(pessoa)));
                    else if (k < 11 && SoLugar(Numero(Campo(pos, CampoPosicao)) ?? 0) != 0) vazios++;
                }
                Vazios = vazios;
                pronto(tatica, lista);
            }, 2f);
        }

    /// Só a referência da tática ativa, com o mesmo contexto que `Lugares` segura (sem ele o jogo devolve vazio).
    public static void Referencia(Equipe eq, Action<TypedValue> pronto)
    {
        string e = NovoEscopo();
        LerTodos(new[] { "Human", "Human.Team.IsFirstTeam" }, topo =>
        {
            Segurar(e + ".Human", Pegar(topo, "Human"));
            Segurar(e + ".Boolean", Pegar(topo, "Human.Team.IsFirstTeam"));
            Segurar(e + ".InPossession", Pegar(topo, "Human.Team.IsFirstTeam"));
            Segurar(e + ".team", eq.Ref);
            LerTodos(new[] { e + ".team.Tactic" }, v => pronto(Pegar(v, e + ".team.Tactic")));
        });
    }

    static string Slot(string e, bool comBola, int k) => $"{e}.Slot{(comBola ? "I" : "O")}{k}";

    static string Escolhida(TypedValue dropdown)
    {
        foreach (var row in Linhas(dropdown))
        {
            var v = Campo(Campo(row, Leitor.LinhaDaOpcao), Leitor.NomeDaLinha);
            if (ComoRegistro(v) != null && Verdade(Campo(v, CampoEscolhido)))
                return LimparNome(Texto(Campo(v, CampoNomeFuncao)));
        }
        return null;
    }

    // ---- posição no campo, para achar o lugar mais parecido de um reserva ----
    public static long SoLugar(long mask) => mask & -3145729L;

    static (float X, float Y) Ponto(long mask)
    {
        float Lado(float d) => (mask & 0x100000) != 0 ? 69f - d : (mask & 0x200000) != 0 ? 69f + d : 69f;
        return SoLugar(mask) switch
        {
            1L => (20, 69), 16L => (84, Lado(14)), 8L => (84, 26), 4L => (84, 112),
            64L => (104, 26), 32L => (104, 112), 128L => (132, Lado(23)),
            1024L => (182, Lado(23)), 512L => (182, 26), 256L => (182, 112),
            8192L => (238, Lado(34)), 4096L => (238, 26), 2048L => (238, 112),
            16384L => (296, Lado(20)), 65536L => (296, 34), 32768L => (296, 104),
            _ => (168, 69),
        };
    }

    /// Titular: as funções do próprio lugar (com e sem bola).
    /// Reserva: só onde a tática tem um lugar na MESMA posição que a melhor posição dele
    /// (com bola e sem bola separadamente); se não houver, não mexe.
    public static (Lugar Com, Lugar Sem, bool Titular) LugarDe(Jogador j, List<Lugar> lugares)
    {
        var meu = lugares.FirstOrDefault(l => l.PessoaId == j.PessoaId && j.PessoaId != 0);
        if (meu != null) return (meu, meu, true);
        if (j.MelhorPosicao == 0) return (null, null, false);
        long melhor = SoLugar(j.MelhorPosicao);
        var com = lugares.FirstOrDefault(l => SoLugar(l.Posicao) == melhor);
        var sem = lugares.FirstOrDefault(l => SoLugar(l.PosicaoSemBola) == melhor);
        return (com, sem, false);
    }
}
