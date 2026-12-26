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
    /// null = leitura boa; senão, o que está mal.
    public static string Defeito(string nome, IReadOnlyCollection<int> valores)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome == "?") return "sem nome";
        if (valores.Count < MinimoAtributos) return $"só {valores.Count} atributos lidos";
        int mal = valores.Count(v => v < 1 || v > 20);
        return mal > 0 ? $"{mal} atributos fora de 1–20" : null;
    }
}
