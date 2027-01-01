using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace TreinoVaz;

/// Aprende sozinho por tentativa e erro, um parâmetro de cada vez:
///   1. mede a linha de base (ganho médio de atributos/mês da equipa em 2 ciclos);
///   2. muda UM parâmetro um passo;
///   3. mede 2 ciclos com a mudança;
///   4. melhorou → mantém e tenta mais um passo no mesmo sentido; piorou → desfaz e marca o sentido como mau;
///      igual → mantém e passa ao parâmetro seguinte.
/// O NORTE é a Eficácia táctica (média dos 4 cartões da equipa principal): se ela cair 3+ pontos, o teste PIOROU
/// mesmo que os atributos tenham subido; se subir 3+ sem perder atributos, MELHOROU.
/// Travas: os limites de cada parâmetro nunca são ultrapassados; condição média a cair abaixo de 85% conta como pior.
internal static class Experimentador
{
    sealed class Param
    {
        public string Nome, Desc; public double Passo, Min, Max;
        public Func<Config, double> Ler; public Action<Config, double> Pôr;
    }

    static readonly Param[] Params =
    {
        new() { Nome = "CondicaoMinimaDupla", Desc = "condição mínima para Dupla", Passo = 2, Min = 85, Max = 98, Ler = c => c.CondicaoMinimaDupla, Pôr = (c, v) => c.CondicaoMinimaDupla = (int)v },
        new() { Nome = "ElogiarAPartir", Desc = "nota para elogiar", Passo = 0.1, Min = 7.0, Max = 8.5, Ler = c => c.ElogiarAPartir, Pôr = (c, v) => c.ElogiarAPartir = v },
        new() { Nome = "IdadeMaxDupla", Desc = "idade máxima para Dupla", Passo = 1, Min = 19, Max = 25, Ler = c => c.IdadeMaxDupla, Pôr = (c, v) => c.IdadeMaxDupla = (int)v },
        new() { Nome = "CriticarAte", Desc = "nota para criticar", Passo = 0.1, Min = 5.5, Max = 7.0, Ler = c => c.CriticarAte, Pôr = (c, v) => c.CriticarAte = v },
        // v1.8.0: "SessoesTaticas" removido — a semana agora usa os 3 turnos e ~9–12 táticas (Semana.Planear)
        new() { Nome = "DiasMinimosFoco", Desc = "dias mínimos antes de trocar o foco", Passo = 7, Min = 14, Max = 42, Ler = c => c.DiasMinimosFoco, Pôr = (c, v) => c.DiasMinimosFoco = (int)v },
        new() { Nome = "PromoverNota", Desc = "nota para treinar com a equipa principal", Passo = 0.1, Min = 7.8, Max = 9.0, Ler = c => Afinador.PromoverNota, Pôr = (c, v) => Afinador.PromoverNota = v },
    };

    // estado
    static string fase = "base";          // base | teste
    static int indice, sentido = -1, desdeDia;
    static double valorAntigo, valorNovo, linhaBase, linhaBaseEf = double.NaN;
    static readonly List<(int Dia, double Ganho, double Cond, double Ef)> pontos = new();
    static readonly Dictionary<string, int> sentidoBom = new();     // +1 / -1 que já rendeu
    static readonly Dictionary<string, int> sentidoMau = new();
    static bool continuar;
    static readonly CultureInfo C = CultureInfo.InvariantCulture;
    static string Arq => Carreira.Arq("experiencias-estado.txt");
    static string Log => Carreira.Arq("experiencias.txt");

    public static void Esquecer()
    {
        fase = "base"; indice = 0; sentido = -1; desdeDia = 0; valorAntigo = valorNovo = linhaBase = 0; linhaBaseEf = double.NaN; continuar = false;
        pontos.Clear(); sentidoBom.Clear(); sentidoMau.Clear();
    }

    /// Um teste que começou "no futuro" (outra carreira, ou o save voltou atrás) nunca acabaria: desfaz a mudança e volta a medir a base.
    public static bool Acertar(int hoje, Config cfg)
    {
        pontos.RemoveAll(p => p.Dia > hoje);
        if (desdeDia <= hoje) return false;
        string linha = "medição da base recomeçada";
        if (fase == "teste")
        {
            var p = Params[indice % Params.Length];
            p.Pôr(cfg, valorAntigo);
            linha = $"{p.Desc} {F(p, valorAntigo)} → {F(p, valorNovo)} | ANULADO: o teste estava marcado para {Data(desdeDia)}, depois da data do jogo | volta a {F(p, valorAntigo)}";
        }
        fase = "base"; desdeDia = hoje; continuar = false;
        Salvar();
        Falhas.Tentar("gravar o diário das experiências", () => File.AppendAllLines(Log, new[] { $"{Data(hoje)} | {linha}" }, new UTF8Encoding(false)));
        return true;
    }

    public static void Carregar()
    {
        Falhas.LerMemoria("estado das experiências", Arq, t =>
        {
            foreach (var l in t)
            {
                var kv = l.Split('=', 2); if (kv.Length != 2) continue;
                string k = kv[0], v = kv[1];
                switch (k)
                {
                    case "fase": fase = v; break;
                    case "indice": indice = int.Parse(v); break;
                    case "sentido": sentido = int.Parse(v); break;
                    case "desde": desdeDia = int.Parse(v); break;
                    case "antigo": valorAntigo = double.Parse(v, C); break;
                    case "novo": valorNovo = double.Parse(v, C); break;
                    case "base": linhaBase = double.Parse(v, C); break;
                    case "baseEf": linhaBaseEf = double.Parse(v, C); break;
                    case "continuar": continuar = v == "1"; break;
                    case "ponto": { var c = v.Split(';'); pontos.Add((int.Parse(c[0]), double.Parse(c[1], C), double.Parse(c[2], C), c.Length > 3 ? double.Parse(c[3], C) : double.NaN)); break; }
                    default:
                        if (k.StartsWith("bom:")) sentidoBom[k[4..]] = int.Parse(v);
                        else if (k.StartsWith("mau:")) sentidoMau[k[4..]] = int.Parse(v);
                        break;
                }
            }
        });
    }

    static void Salvar()
    {
        var l = new List<string> { "fase=" + fase, "indice=" + indice, "sentido=" + sentido, "desde=" + desdeDia,
            "antigo=" + valorAntigo.ToString(C), "novo=" + valorNovo.ToString(C), "base=" + linhaBase.ToString(C), "baseEf=" + linhaBaseEf.ToString(C), "continuar=" + (continuar ? "1" : "0") };
        l.AddRange(pontos.TakeLast(40).Select(p => $"ponto={p.Dia};{p.Ganho.ToString(C)};{p.Cond.ToString(C)};{p.Ef.ToString(C)}"));
        l.AddRange(sentidoBom.Select(kv => $"bom:{kv.Key}={kv.Value}"));
        l.AddRange(sentidoMau.Select(kv => $"mau:{kv.Key}={kv.Value}"));
        Falhas.GravarMemoria("estado das experiências", Arq, l);
    }

    // v1.7.0: uma medida não vale nada antes de o jogador ter tempo de responder. Base e teste precisam de
    // pelo menos 2 medidas E de MinDias dias de jogo; o teste do próprio intervalo do foco precisa de 2× o valor testado.
    const int MinDias = 21;
    static int DiasNecessarios(Param p) => p.Nome == "DiasMinimosFoco" ? Math.Max(MinDias, (int)(2 * valorNovo)) : MinDias;

    static string F(Param p, double v) => p.Passo < 1 ? v.ToString("0.0", C) : v.ToString("0", C);
    static string Data(int dia) => DateOnly.FromDayNumber(dia).ToString("dd/MM/yyyy");

    /// Um ponto de medida por ciclo (ganho médio/mês desde o ciclo anterior e condição média). Devolve linhas para o relatório.
    static double MediaEf(IEnumerable<(int Dia, double Ganho, double Cond, double Ef)> l)
    {
        var v = l.Select(p => p.Ef).Where(x => !double.IsNaN(x)).ToList();
        return v.Count > 0 ? v.Average() : double.NaN;
    }
    static string Ef(double x) => double.IsNaN(x) ? "?" : x.ToString("0.0", C);

    public static List<string> Ciclo(int dia, double ganho, double cond, Config cfg)
    {
        var rel = new List<string> { "== Experiências (aprende por tentativa e erro; o norte é a Eficácia táctica)" };
        double ef = Semana.EficaciaPrincipal;
        rel.Add($"  eficácia táctica (média dos 4 cartões, equipa principal): {Ef(ef)}" + (Semana.EficaciaDetalhe != "" ? $" — {Semana.EficaciaDetalhe}" : ""));
        if (double.IsNaN(ganho)) { rel.Add("  sem medida neste ciclo."); return rel; }
        pontos.Add((dia, ganho, cond, ef));
        if (fase == "base" && desdeDia <= 0) desdeDia = pontos.Min(p => p.Dia) - 1;      // v1.34.0: carreira nova: contava "739635 dias" e fechava a linha de base em 2 ciclos
        var depois = pontos.Where(p => p.Dia > desdeDia).ToList();
        var p0 = Params[indice % Params.Length];

        if (fase == "teste")
        {
            int nec = DiasNecessarios(p0);
            rel.Add($"  em teste: {p0.Desc} {F(p0, valorAntigo)} → {F(p0, valorNovo)} desde {Data(desdeDia)} ({depois.Count} medidas, {dia - desdeDia}/{nec} dias)");
            if (depois.Count >= 2 && dia - desdeDia >= nec)
            {
                double res = depois.Average(p => p.Ganho), condM = depois.Average(p => p.Cond);
                double limiar = Math.Max(0.3, Math.Abs(linhaBase) * 0.15);
                string veredito; bool manter;
                double efT = MediaEf(depois);
                double dEf = double.IsNaN(efT) || double.IsNaN(linhaBaseEf) ? double.NaN : efT - linhaBaseEf;
                string txt = $"atributos {res:+0.00;-0.00} vs base {linhaBase:+0.00;-0.00}/mês; eficácia {Ef(efT)} vs base {Ef(linhaBaseEf)}";
                bool efCaiu = !double.IsNaN(dEf) && dEf <= -3, efSubiu = !double.IsNaN(dEf) && dEf >= 3;
                if (condM < 85) { veredito = $"PIOROU (condição média caiu para {condM:0}%; {txt})"; manter = false; }
                else if (efCaiu) { veredito = $"PIOROU (a eficácia táctica caiu {dEf:0.0}; {txt})"; manter = false; }
                else if (res < linhaBase - limiar && !efSubiu) { veredito = $"PIOROU ({txt})"; manter = false; }
                else if (efSubiu && res >= linhaBase - limiar) { veredito = $"MELHOROU (a eficácia táctica subiu {dEf:+0.0}; {txt})"; manter = true; }
                else if (res > linhaBase + limiar && (double.IsNaN(dEf) || dEf > -1)) { veredito = $"MELHOROU ({txt})"; manter = true; }
                else { veredito = $"IGUAL ({txt})"; manter = true; }

                if (!manter)
                {
                    p0.Pôr(cfg, valorAntigo);
                    sentidoMau[p0.Nome] = sentido; sentidoBom.Remove(p0.Nome);
                    continuar = false; indice++;
                    fase = "base"; desdeDia = dia;           // volta a medir a base com o valor antigo
                }
                else
                {
                    bool melhorou = veredito.StartsWith("MELHOROU");
                    if (melhorou) { sentidoBom[p0.Nome] = sentido; sentidoMau.Remove(p0.Nome); }
                    continuar = melhorou;
                    if (!melhorou) indice++;
                    linhaBase = res; linhaBaseEf = efT;      // a medida do teste já é a base do valor mantido
                    fase = "pronto";
                }
                string linha = $"{Data(dia)} | {p0.Desc} {F(p0, valorAntigo)} → {F(p0, valorNovo)} | {veredito} | " + (manter ? "MANTIDO" : $"DESFEITO (volta a {F(p0, valorAntigo)})");
                rel.Add("  " + linha);
                Falhas.Tentar("gravar o diário das experiências", () => File.AppendAllLines(Log, new[] { linha }, new UTF8Encoding(false)));
            }
        }
        else if (fase == "base")
        {
            rel.Add($"  a medir a linha de base ({depois.Count} medidas, {dia - desdeDia}/{MinDias} dias): " + string.Join(", ", depois.Select(p => $"{p.Ganho:+0.00;-0.00}/mês")));
            if (depois.Count >= 2 && dia - desdeDia >= MinDias) { linhaBase = depois.Average(p => p.Ganho); linhaBaseEf = MediaEf(depois); fase = "pronto"; }
        }

        if (fase == "pronto") Começar(dia, cfg, rel);
        Salvar();
        rel.Add("  valores atuais: " + string.Join(", ", Params.Select(p => $"{p.Desc} {F(p, p.Ler(cfg))}")));
        return rel;
    }

    static void Começar(int dia, Config cfg, List<string> rel)
    {
        for (int tentativa = 0; tentativa < Params.Length * 2; tentativa++)
        {
            var p = Params[indice % Params.Length];
            double atual = p.Ler(cfg);
            var sentidos = new List<int>();
            if (continuar && sentidoBom.TryGetValue(p.Nome, out var bom)) sentidos.Add(bom);
            if (sentidoMau.TryGetValue(p.Nome, out var mau)) sentidos.Add(-mau);
            sentidos.Add(sentido == 0 ? 1 : -sentido); sentidos.Add(1); sentidos.Add(-1);
            foreach (var s in sentidos.Distinct())
            {
                if (sentidoMau.TryGetValue(p.Nome, out var m) && m == s && !continuar) continue;   // este sentido já piorou
                double novo = Math.Round(Math.Clamp(atual + s * p.Passo, p.Min, p.Max), 2);
                if (Math.Abs(novo - atual) < 1e-9) continue;                                     // bateu no limite
                valorAntigo = atual; valorNovo = novo; sentido = s; desdeDia = dia; fase = "teste";
                p.Pôr(cfg, novo);
                rel.Add($"  NOVO TESTE: {p.Desc} {F(p, atual)} → {F(p, novo)} (linha de base {linhaBase:+0.00;-0.00}/mês). Resultado em {DiasNecessarios(p)} dias de jogo (mín. 2 medidas).");
                Falhas.Tentar("gravar o diário das experiências", () => File.AppendAllLines(Log, new[] { $"{Data(dia)} | começa teste: {p.Desc} {F(p, atual)} → {F(p, novo)} | base {linhaBase:+0.00;-0.00}/mês" }, new UTF8Encoding(false)));
                return;
            }
            // os dois sentidos esgotados para este parâmetro: considera-o afinado e esquece o "mau" para reavaliar mais tarde
            sentidoMau.Remove(p.Nome); continuar = false; indice++;
        }
        fase = "base"; desdeDia = dia;
        rel.Add("  nenhum teste possível agora (todos nos limites); volto a medir.");
    }
}
