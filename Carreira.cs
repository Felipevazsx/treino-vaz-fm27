using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TreinoVaz;

/// v1.25.0: cada carreira tem a sua pasta (BepInEx\TreinoVaz\carreiras\<clube>-<treinador>). Antes todas usavam os mesmos
/// ficheiros: um teste começado em 2030 numa carreira ficou à espera de 2030 na outra, que ia em 2026.
/// O número de "carreira" que o jogo dá muda a cada arranque, por isso a chave é clube + treinador.
/// Se o save voltar atrás no tempo, o que foi escrito "no futuro" é guardado à parte e retirado.
/// Este ficheiro só mexe em ficheiros e datas (nada do jogo), para se poder testar fora do jogo.
internal static class Carreira
{
    public const int IntervaloMaximo = 200;      // dias sem fotografias a partir dos quais os dados antigos são de outra carreira
    public static string Chave { get; private set; } = "";
    public static bool Aberta => Chave != "";
    static int ultimoDia;
    static string candidata = ""; static int diaCandidato;

    /// Ficheiros que pertencem a uma carreira e a coluna onde está o dia (-1 = sem dia).
    static readonly (string Nome, int Coluna)[] Ficheiros =
    {
        ("evolucao.csv", 0), ("eficacia-historico.csv", 0), ("funcoes-memoria.txt", 1), ("promovidos.txt", 1), ("memoria-focos.txt", 2),
        ("memoria-dias.txt", 2), ("novas-posicoes.txt", 2), ("mensal-ultimo.txt", 0), ("auto-estado.txt", 0),
        ("mentoria-estado.txt", -1), ("afinacao.txt", -1), ("experiencias-estado.txt", -1), ("experiencias.txt", -1), ("relatorio-mensal.txt", -1),
    };

    /// v1.32.0: o que os scripts escrevem para o painel. Os números dos jogadores são de um save: noutro podem ser de outra pessoa.
    static readonly string[] Painel =
    {
        "sugestoes-topo.txt", "contratacoes.txt", "compras.txt", "propostas-minimos.txt",
        "diretor.txt", "diretor-painel.txt", "diretor-aviso.txt", "diretor-estado.json", "diretor-accoes.txt",
        "escalacao.txt", "escalacao-painel.txt", "escalacao-lugares.txt", "escalacao-datas.txt", "escalacao-habituais.txt", "escalacao-adversario.txt", "escalacao-vivo.txt",
        "evolucao-painel.txt", "evolucao-prioridade.txt", "evolucao-habilidade.csv", "inscricao.txt", "inscricao-valor.txt", "adversario-lido.txt",
    };

    /// Os scripts escrevem sempre na pasta principal. Quando a carreira muda, guarda ali os ficheiros da anterior e traz os desta.
    /// Sem dono conhecido vão para "sem-dono": não se adivinha. Devolve true se trocou (é preciso esquecer o que está em memória).
    public static bool TrocarPainel(string raiz, string chave)
    {
        string dono = Path.Combine(raiz, "painel-dono.txt"), antes = File.Exists(dono) ? File.ReadAllText(dono).Trim() : "";
        if (antes == chave) return false;
        Mover(raiz, Path.Combine(raiz, "carreiras", antes == "" ? "sem-dono" : antes, "painel"));
        Mover(Path.Combine(raiz, "carreiras", chave, "painel"), raiz);
        File.WriteAllText(dono, chave);
        return true;
    }

    static void Mover(string de, string para)
    {
        foreach (var nome in Painel)
        {
            string f = Path.Combine(de, nome);
            if (!File.Exists(f)) continue;
            Directory.CreateDirectory(para);
            File.Move(f, Path.Combine(para, nome), true);
        }
    }

    public static string Pasta => Path.Combine(Plugin.Pasta, "carreiras", Aberta ? Chave : throw new InvalidOperationException("carreira por identificar"));
    public static string Arq(string nome) => Path.Combine(Pasta, nome);

    /// Só muda de carreira (ou recua no tempo) quando duas leituras seguidas concordam (o mesmo clube, a data igual ou pouco depois): enquanto um save carrega,
    /// o jogo pode dar o clube de um e a data do outro. Devolve true se é preciso recarregar as memórias.
    public static bool Ver(string chave, int dia, out bool pronta)
    {
        pronta = false;
        if (string.IsNullOrEmpty(chave) || dia <= 0) { candidata = ""; return false; }
        if (chave == Chave && dia >= ultimoDia) { ultimoDia = dia; candidata = ""; pronta = true; return false; }
        if (candidata != chave || dia < diaCandidato || dia - diaCandidato > 30) { candidata = chave; diaCandidato = dia; return false; }
        string p = Path.Combine(Plugin.Pasta, "carreiras", chave);
        if (!Directory.Exists(p)) Criar(Plugin.Pasta, p, dia); else Podar(p, dia);
        Chave = chave; ultimoDia = dia; candidata = ""; pronta = true;
        return true;
    }

    /// Carreira nova. Se os ficheiros antigos (sem pasta) tiverem fotografias recentes desta altura, são desta carreira: copia-os
    /// (os originais ficam onde estavam) sem as linhas de outra época e sem leituras estragadas.
    static void Criar(string antiga, string pasta, int hoje)
    {
        string tmp = pasta + ".tmp";
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        Directory.CreateDirectory(tmp);
        int inicio = InicioDaEpoca(Path.Combine(antiga, "evolucao.csv"), hoje);
        if (inicio > 0)
        {
            foreach (var (nome, _) in Ficheiros)
                if (File.Exists(Path.Combine(antiga, nome))) File.Copy(Path.Combine(antiga, nome), Path.Combine(tmp, nome));
            Limpar(tmp, inicio, hoje);
            TirarFotosMas(Path.Combine(tmp, "evolucao.csv"));
            Plugin.Log.LogInfo($"[Treino] carreira nova: aproveitei a memória antiga desde {DateOnly.FromDayNumber(inicio):dd/MM/yyyy}");
        }
        Directory.Move(tmp, pasta);      // só aparece quando está completa
    }

    /// Primeiro dia do bloco de fotografias que chega até hoje; 0 = os dados antigos não são desta carreira.
    public static int InicioDaEpoca(string evolucao, int hoje)
    {
        if (!File.Exists(evolucao)) return 0;
        int inicio = hoje; bool achou = false;
        foreach (int d in File.ReadLines(evolucao).Select(l => Dia(l, 0)).Where(d => d > 0 && d <= hoje).Distinct().OrderByDescending(d => d))
        {
            if (inicio - d > IntervaloMaximo) break;
            inicio = d; achou = true;
        }
        return achou ? inicio : 0;
    }

    static int Dia(string linha, int coluna)
    {
        var c = linha.TrimStart('\uFEFF').Split(';');
        return c.Length > coluna && int.TryParse(c[coluna].Trim(), out var d) ? d : -1;
    }

    static void Podar(string pasta, int hoje)
    {
        bool futuro = Ficheiros.Where(f => f.Coluna >= 0).Any(f => File.Exists(Path.Combine(pasta, f.Nome)) && File.ReadLines(Path.Combine(pasta, f.Nome)).Any(l => Dia(l, f.Coluna) > hoje));
        if (!futuro) return;
        string copia = Path.Combine(pasta, "antes-de-recuar-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        Directory.CreateDirectory(copia);
        foreach (var (nome, _) in Ficheiros) if (File.Exists(Path.Combine(pasta, nome))) File.Copy(Path.Combine(pasta, nome), Path.Combine(copia, nome));
        Limpar(pasta, 0, hoje);
        Plugin.Log.LogInfo($"[Treino] o save voltou a {DateOnly.FromDayNumber(hoje):dd/MM/yyyy}: retirei a memória posterior (cópia em {Path.GetFileName(copia)})");
    }

    /// Fica só com as linhas entre os dois dias (linhas sem dia, como o cabeçalho, ficam).
    static void Limpar(string pasta, int desde, int hoje)
    {
        foreach (var (nome, col) in Ficheiros)
        {
            string f = Path.Combine(pasta, nome);
            if (col < 0 || !File.Exists(f)) continue;
            var todas = File.ReadAllLines(f, Encoding.UTF8);
            var boas = todas.Where(l => { int d = Dia(l, col); return d < 0 || (d >= desde && d <= hoje); }).ToArray();
            if (boas.Length == todas.Length) continue;
            if (boas.Length == 0) File.Delete(f); else File.WriteAllLines(f, boas, new UTF8Encoding(false));
        }
    }

    static bool Provisorio(string nome) => nome.StartsWith("Equipe ") && int.TryParse(nome.Substring(7), out _);

    /// v1.25.2: linhas gravadas com "Equipe 1/2/3" (o jogo não disse o nome) passam para a equipa verdadeira. Quem a diz são os
    /// jogadores: a equipa em que estavam na fotografia mais próxima. Sem maioria clara a linha fica como está. Devolve quantas emendou.
    public static int EmendarNomes()
    {
        string fe = Arq("evolucao.csv"), fh = Arq("eficacia-historico.csv");
        if (!File.Exists(fe)) return 0;
        var evo = File.ReadAllLines(fe, Encoding.UTF8).Select(l => l.Split(';')).ToList();
        var hist = File.Exists(fh) ? File.ReadAllLines(fh, Encoding.UTF8).Select(l => l.Split(';')).ToList() : new List<string[]>();
        bool Foto(string[] c) => c.Length >= 12 && int.TryParse(c[0], out _);
        if (!evo.Any(c => Foto(c) && Provisorio(c[3])) && !hist.Any(c => c.Length == 4 && Provisorio(c[1]))) return 0;

        var certas = evo.Where(c => Foto(c) && !Provisorio(c[3])).GroupBy(c => c[1]).ToDictionary(g => g.Key, g => g.Select(c => (Dia: int.Parse(c[0]), Eq: c[3])).ToList());
        var doDia = new Dictionary<(string Dia, string Prov), string>();
        foreach (var g in evo.Where(c => Foto(c) && Provisorio(c[3])).GroupBy(c => (c[0], c[3])))
        {
            int dia = int.Parse(g.Key.Item1);
            var votos = g.Where(c => certas.ContainsKey(c[1])).Select(c => certas[c[1]].OrderBy(x => Math.Abs(x.Dia - dia)).First().Eq).GroupBy(x => x).OrderByDescending(x => x.Count()).ToList();
            if (votos.Count > 0 && votos[0].Count() * 3 >= votos.Sum(v => v.Count()) * 2) doDia[g.Key] = votos[0].Key;
        }
        // dias sem fotografias: o lugar na lista é sempre da mesma equipa, se todos os dias conhecidos concordarem
        var geral = doDia.GroupBy(k => k.Key.Prov).Where(g => g.Select(x => x.Value).Distinct().Count() == 1).ToDictionary(g => g.Key, g => g.First().Value);
        string Certo(string dia, string prov) => doDia.TryGetValue((dia, prov), out var n) || geral.TryGetValue(prov, out n) ? n : prov;

        int feitas = 0;
        foreach (var c in evo.Where(c => Foto(c) && Provisorio(c[3]))) { string n = Certo(c[0], c[3]); if (n != c[3]) { c[3] = n; feitas++; } }
        foreach (var c in hist.Where(c => c.Length == 4 && Provisorio(c[1]))) { string n = Certo(c[0], c[1]); if (n != c[1]) { c[1] = n; feitas++; } }
        if (feitas == 0) return 0;
        var vistos = new HashSet<string>();
        hist = hist.Where(c => c.Length != 4 || vistos.Add(c[0] + ";" + c[1] + ";" + c[2])).ToList();     // o mesmo dia podia ter sido lido outra vez já com nome
        string copia = Arq("antes-dos-nomes-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")); Directory.CreateDirectory(copia);
        foreach (var f in new[] { fe, fh }) if (File.Exists(f)) File.Copy(f, Path.Combine(copia, Path.GetFileName(f)));
        File.WriteAllLines(fe, evo.Select(c => string.Join(";", c)), new UTF8Encoding(false));
        if (hist.Count > 0) File.WriteAllLines(fh, hist.Select(c => string.Join(";", c)), new UTF8Encoding(false));
        Plugin.Log.LogInfo($"[Treino] nomes das equipas: emendei {feitas} linhas do histórico (cópia em {Path.GetFileName(copia)})");
        return feitas;
    }

    static void TirarFotosMas(string f)
    {
        if (!File.Exists(f)) return;
        var l = File.ReadAllLines(f, Encoding.UTF8);
        File.WriteAllLines(f, l.Where((x, i) => i == 0 || Afinador.FotoBoa(x)), new UTF8Encoding(false));
    }
}

/// v1.25.0: uma leitura sem atributos (o jogo não respondeu a tempo) valia "soma 0": um ciclo chegou a medir +602 atributos por mês.
internal static class Leitura
{
    public const int MinimoAtributos = 40;       // o jogo dá 49
    /// v1.31.0: a leitura feita enquanto o ecrã muda só serve se nenhum destes campos faltar.
    public static bool Completa(long id, bool semDefeito, int condicao, double? nota, int intensidades, bool podeFoco, int focos, int posicoes, bool relatorio, bool conversas, params string[] textos)
        => id != 0 && semDefeito && condicao >= 0 && nota.HasValue && intensidades >= 4 && (!podeFoco || focos > 0) && posicoes > 0 && relatorio && conversas && textos.All(t => !string.IsNullOrWhiteSpace(t));

    /// null = leitura boa; senão, o que está mal.
    public static string Defeito(string nome, IReadOnlyCollection<int> valores)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome == "?") return "sem nome";
        if (valores.Count < MinimoAtributos) return $"só {valores.Count} atributos lidos";
        int mal = valores.Count(v => v < 1 || v > 20);
        return mal > 0 ? $"{mal} atributos fora de 1–20" : null;
    }
}
