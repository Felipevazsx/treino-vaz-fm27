using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TreinoVaz
{
    // O mínimo do plugin para correr estas regras sem o jogo.
    class Registo { public void LogInfo(object o) { } public void LogWarning(object o) => Testes.Avisos.Add(o.ToString()); }
    static class Plugin { public static string Pasta; public static Registo Log = new(); }
    static class Semana { public static double EficaciaPrincipal = 70; public static string EficaciaDetalhe = ""; public static int MaxTaticas = 2; }
    static class Memoria { public static int Hoje => 0; }

    static class Testes
    {
        public static readonly List<string> Avisos = new();
        static int falhas, feitos;
        static void Ver(bool ok, string o) { feitos++; if (!ok) falhas++; Console.WriteLine((ok ? "ok     " : "FALHOU ") + o); }

        const int Hoje = 740313, Futuro = 741216;    // 28/11/2027 e 20/05/2030
        static string Foto(int dia, int id, int soma, string nome = "Jogador", string foco = "Passe") => $"{dia};{id};{nome};Equipa;1;20;{soma};7.00;95;Intensidade Normal;{foco};";
        static string P(params string[] p) => Path.Combine(new[] { Plugin.Pasta }.Concat(p).ToArray());

        static void Pasta()
        {
            Plugin.Pasta = Path.Combine(Path.GetTempPath(), "treinovaz-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(Plugin.Pasta);
        }

        static void Antigos()
        {
            File.WriteAllLines(P("evolucao.csv"), new[] { "dia;id;nome;equipe;principal;idade;soma;nota;cond;intensidade;foco;conversa",
                Foto(739000, 9, 300), Foto(740297, 1, 400), Foto(740297, 2, 400), Foto(740304, 1, 0, "?"), Foto(740304, 2, 0), Foto(740311, 1, 401), Foto(740311, 2, 401), Foto(Futuro, 3, 500) });
            File.WriteAllLines(P("auto-estado.txt"), new[] { "740311;0" });
            File.WriteAllLines(P("funcoes-memoria.txt"), new[] { "1;740300", "3;" + Futuro });
            File.WriteAllLines(P("memoria-dias.txt"), new[] { "1;intens;740300", "3;intens;" + Futuro });
            File.WriteAllLines(P("memoria-focos.txt"), new[] { "1;Passe;740300;50;Cardio;740340", "3;Passe;" + Futuro + ";50" });
            File.WriteAllLines(P("afinacao.txt"), new[] { "ElogiarAPartir=7.40", "CondicaoMinimaDupla=92", "foco:Passe=0.500" });
            File.WriteAllLines(P("experiencias-estado.txt"), new[] { "fase=teste", "indice=1", "sentido=-1", "desde=" + Futuro, "antigo=7.5", "novo=7.4", "base=0.83", "baseEf=64", "continuar=0", "ponto=740311;0.8;97;76", $"ponto={Futuro};1;97;76" });
        }

        /// O mesmo que Plugin.CarregarCarreira faz para a afinação.
        static bool Carregar(Config c, int hoje)
        {
            Afinador.Esquecer(); Experimentador.Esquecer(); c.Afinaveis = new Config().Afinaveis;
            Afinador.Carregar(c); Experimentador.Carregar();
            bool a = Experimentador.Acertar(hoje, c); if (a) { Afinador.RefazerPesos(); Afinador.Salvar(c); }
            return a;
        }

        static int Main(string[] args)
        {
            if (args.Length == 2) return Reais(args[0], int.Parse(args[1]));
            Pasta(); Antigos(); var c = new Config();

            Ver(!Carreira.Ver(null, Hoje, out var pronta) && !pronta && !Carreira.Aberta, "sem clube nem treinador não abre carreira");
            Ver(!Carreira.Ver("10-1", Hoje, out pronta) && !pronta, "uma leitura só não chega");
            Ver(!Carreira.Ver("20-1", Hoje, out pronta) && !pronta, "leitura seguinte de outro clube não confirma");
            Carreira.Ver("10-1", Hoje, out _);
            Ver(Carreira.Ver("10-1", Hoje + 1, out pronta) && pronta, "a segunda leitura abre, mesmo com o dia a avançar");

            string[] L(string n) => File.ReadAllLines(Carreira.Arq(n));
            Ver(L("evolucao.csv").Length == 5, "aproveita as fotografias desta época, sem as estragadas, as de outra carreira e as do futuro");
            Ver(L("funcoes-memoria.txt").SequenceEqual(new[] { "1;740300" }) && L("memoria-dias.txt").Length == 1, "memórias por jogador sem datas futuras");
            Ver(L("memoria-focos.txt").SequenceEqual(new[] { "1;Passe;740300;50;Cardio;740340" }), "bloqueio de foco até uma data futura é válido e fica");
            Ver(L("auto-estado.txt")[0] == "740311;0", "mantém o último ciclo");
            Ver(File.ReadAllLines(P("evolucao.csv")).Length == 9, "os ficheiros antigos não são alterados");

            Ver(Carregar(c, Hoje) && c.ElogiarAPartir == 7.5, "teste marcado para 2030 é anulado e o valor antigo volta");
            Ver(c.CondicaoMinimaDupla == 92, "o que já estava aprendido fica");
            Ver(Afinador.PesoFoco["Passe"] == 1.0, "peso do foco refeito só com as fotografias boas (rende o mesmo que a média: 1,0)");
            Ver(!Carregar(c, Hoje) && c.ElogiarAPartir == 7.5, "ao reabrir não anula outra vez");

            // a aprendizagem anda mesmo: base de 21 dias e depois um teste novo, que também acaba
            string rel = "";
            for (int d = Hoje + 7; d <= Hoje + 56; d += 7) rel += string.Join("\n", Experimentador.Ciclo(d, 0.8, 95, c));
            Ver(rel.Contains("NOVO TESTE"), "depois de 21 dias de base começa um teste");
            Ver(rel.Contains("MANTIDO"), "o teste chega ao fim");

            // fechar um ciclo com uma leitura estragada no histórico
            File.AppendAllLines(Carreira.Arq("evolucao.csv"), new[] { Foto(Hoje + 7, 1, 0, "?"), Foto(Hoje + 7, 2, 402) });
            var fim = Afinador.Fechar(new List<Afinador.Foto> { F(Hoje + 14, 1, 403), F(Hoje + 14, 2, 403) }, c);
            Ver(fim.Any(l => l.Contains("1 jogadores comparados")) && !fim.Any(l => l.StartsWith("  erro")), "leitura a zero não entra na comparação");

            // outra carreira e voltar
            Ver(Abrir("30-2", 741223), "abre outra carreira");
            Ver(File.ReadAllLines(Carreira.Arq("evolucao.csv")).Length == 2, "a outra carreira só recebe as fotografias dela");
            Ver(Abrir("40-2", 730000) && Directory.GetFiles(Carreira.Pasta).Length == 0, "carreira sem dados antigos começa vazia");
            Ver(Abrir("10-1", Hoje + 14) && L("evolucao.csv").Length == 9, "voltar à primeira carreira encontra tudo");

            // o save voltou atrás
            Ver(Abrir("10-1", Hoje) && L("evolucao.csv").Length == 5, "recuar no tempo retira o que veio depois");
            Ver(Directory.GetDirectories(Carreira.Pasta, "antes-de-recuar-*").Length == 1, "e guarda uma cópia");
            Ver(!Carreira.Ver("10-1", Hoje + 1, out pronta) && pronta, "um dia normal não recarrega nada");

            // v1.32.0: as sugestões e as ordens de uma carreira não passam para outra
            string raiz = Path.Combine(Path.GetTempPath(), "treino-painel-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(raiz);
            string ordens = Path.Combine(raiz, "diretor-accoes.txt");
            File.WriteAllText(ordens, "A");
            Ver(Carreira.TrocarPainel(raiz, "1-1") && !File.Exists(ordens) && File.Exists(Path.Combine(raiz, "carreiras", "sem-dono", "painel", "diretor-accoes.txt")), "painel sem dono fica guardado à parte");
            File.WriteAllText(ordens, "B");
            Ver(!Carreira.TrocarPainel(raiz, "1-1") && File.ReadAllText(ordens) == "B", "a mesma carreira não mexe no painel");
            Ver(Carreira.TrocarPainel(raiz, "2-2") && !File.Exists(ordens), "outra carreira começa sem as ordens da anterior");
            File.WriteAllText(ordens, "C");
            Ver(Carreira.TrocarPainel(raiz, "1-1") && File.ReadAllText(ordens) == "B", "ao voltar, recupera o painel dela");
            Ver(Carreira.TrocarPainel(raiz, "2-2") && File.ReadAllText(ordens) == "C", "e a outra também");
            Directory.Delete(raiz, true);

            var bons = Enumerable.Repeat(10, 49).ToList();
            Ver(Leitura.Defeito("Ana", bons) == null, "leitura completa é aceite");
            Ver(Leitura.Defeito("?", bons) != null && Leitura.Defeito("Ana", new List<int>()) != null, "sem nome ou sem atributos é recusada");
            bool Leu(long id = 7, bool bom = true, int cond = 90, double? nota = 7, int intens = 5, bool podeFoco = true, int focos = 9, int pos = 14, bool rel = true, bool conv = true, string foco = "Passe")
                => Leitura.Completa(id, bom, cond, nota, intens, podeFoco, focos, pos, rel, conv, foco, "Normal");
            Ver(Leu() && Leu(podeFoco: false, focos: 0), "leitura antecipada completa serve");
            Ver(!Leu(id: 0) && !Leu(bom: false) && !Leu(cond: -1) && !Leu(nota: null) && !Leu(intens: 0) && !Leu(focos: 0) && !Leu(pos: 0) && !Leu(rel: false) && !Leu(conv: false) && !Leu(foco: "") && !Leu(foco: null), "leitura antecipada com um campo em falta é relida");
            Ver(Leitura.Defeito("Ana", bons.Skip(1).Append(0).ToList()) != null, "um atributo a zero é recusado");
            Ver(Fisio.Corrige(true, 3, 2, 10001, 0) && Fisio.Corrige(true, 2, 1, 10000, 1), "fisio recusa Dupla ou Normal acabadas de pôr: desce logo");
            Ver(!Fisio.Corrige(false, 3, 2, 10001, 0), "não mexe no que o plugin não mudou neste ciclo");
            Ver(!Fisio.Corrige(true, 3, 2, null, 0) && !Fisio.Corrige(true, 1, 2, 10001, 0) && !Fisio.Corrige(true, 4, 2, 10001, 0), "sem pedido do fisio, a subir ou em repouso médico não mexe");
            Ver(!Fisio.Corrige(true, 2, 1, 10000, 2), "no máximo duas descidas por jogador, para a verificação acabar");
            CompraRegra.Dados Compra(long verba, long folga, long total, long agora) => new() { PodePropor = true, Verba = verba, FolgaSemanal = folga, Total = total, Agora = agora, ValorMin = total };
            CompraRegra.Dados Livre(long verba, long folga) => new() { PodePropor = true, Contrato = true, AceitaNegociar = true, Verba = verba, FolgaSemanal = folga, Salario = 49406, Premio = 2357417, Agente = 364871 };
            CompraRegra.Veredito Custo(CompraRegra.Dados d) => CompraRegra.Ver(d).V;
            Ver(Custo(Compra(0, -12192, 19062126, 19062126)) == CompraRegra.Veredito.NaoCabe && CompraRegra.Ver(Compra(0, -12192, 19062126, 19062126)).Texto.Contains("faltam R$132,5M de verba"), "verba a zero: o goleiro de R$132,5M não cabe");
            Ver(Custo(Compra(20000000, 5000, 19062126, 19062126)) == CompraRegra.Veredito.Cabe, "com verba e folga de salários cabe");
            Ver(Custo(Compra(1000000, 5000, 2949234, 503528)) == CompraRegra.Veredito.SoEmPrestacoes, "só a primeira prestação cabe na verba");
            Ver(Custo(Compra(20000000, -1, 1000, 1000)) == CompraRegra.Veredito.NaoCabe, "sem folga de salários não cabe, mesmo com verba");
            Ver(Custo(Livre(0, 60000)) == CompraRegra.Veredito.NaoCabe && Custo(Livre(3000000, 60000)) == CompraRegra.Veredito.Cabe && Custo(Livre(3000000, 40000)) == CompraRegra.Veredito.NaoCabe, "sem taxa também conta prémio, agente e salário");
            var teto = Livre(3000000, 60000); teto.Direcao.Add("o prémio"); Ver(Custo(teto) == CompraRegra.Veredito.NaoCabe, "o que a direção não autoriza não cabe");
            var recusa = Livre(3000000, 60000); recusa.AceitaNegociar = false; Ver(Custo(recusa) == CompraRegra.Veredito.NaoDa && Custo(new CompraRegra.Dados()) == CompraRegra.Veredito.NaoDa, "quem não negoceia ou não aceita proposta não dá");
            var meio = Compra(20000000, 5000, 1000, 1000); meio.Verba = null; Ver(Custo(meio) == CompraRegra.Veredito.SemDados && Custo(Compra(20000000, 5000, 0, 0)) == CompraRegra.Veredito.SemDados, "com um dado em falta nunca diz que cabe");
            var promessa = Compra(1000000, 5000, 251764, 251764); promessa.ValorMin = 17263812; var (vp, tp) = CompraRegra.Ver(promessa);
            Ver(vp == CompraRegra.Veredito.NaoCabe && tp.Contains("pelo menos R$120M"), "valor simbólico na folha não conta: vale a avaliação");
            promessa.ValorMin = null; Ver(Custo(promessa) == CompraRegra.Veredito.SemDados, "sem avaliação não diz que cabe");
            promessa.AcabaContrato = true; Ver(Custo(promessa) == CompraRegra.Veredito.Cabe, "em fim de contrato o preço baixo é a sério");
            PropostaRegra.Dados Pedido(string tipo, int minimo) => new() { Tipo = tipo, Minimo = minimo, PodeRejeitar = true, PodeAceitar = true, Taxa = "R$3,8M", TotalBruto = 38, ValorBruto = 40 };
            // v1.36.0: empréstimos só para onde joga
            {
            PropostaRegra.Decisao Emp(bool? joga, bool pode = true) { var q = Pedido("Empréstimo", 200); q.PodeEmprestar = pode; q.JogaLa = joga; return PropostaRegra.Decidir(q).D; }
            Ver(Emp(true) == PropostaRegra.Decisao.Aceitar && Emp(false) == PropostaRegra.Decisao.Rejeitar && Emp(null) == PropostaRegra.Decisao.Aceitar && Emp(true, false) == PropostaRegra.Decisao.Rejeitar, "empréstimo: aceite onde joga, recusado onde não joga, sem dados fica como antes");
            var listaOnde = PropostaRegra.ClubesOndeJoga(new[] { "CLUBE\t50331823", "7\t11,12", "8\t" }, 50331823);
            Ver(PropostaRegra.JogaNo(listaOnde, 7, 12) == true && PropostaRegra.JogaNo(listaOnde, 7, 13) == false && PropostaRegra.JogaNo(listaOnde, 8, 13) == false && PropostaRegra.JogaNo(listaOnde, 9, 12) == null && PropostaRegra.JogaNo(listaOnde, 7, null) == null, "lista de clubes onde joga");
            Ver(PropostaRegra.ClubesOndeJoga(new[] { "CLUBE\t1", "7\t11" }, 50331823) == null, "lista de outro clube não se usa");
            // v1.36.0: a semana. Jogos ao domingo e à quarta
            int Conta(bool jovens, bool crescer, int[] jogos, params SemanaRegra.Turno[] que)
            {
                int n = 0, livres = 0, vesp = 0; bool fis = false;
                for (int dia = 0; dia < 7; dia++)
                {
                    if (jogos.Contains(dia)) continue;
                    int? de = jogos.Where(x => x < dia).Select(x => (int?)(dia - x)).Min(), at = jogos.Where(x => x > dia).Select(x => (int?)(x - dia)).Min();
                    bool livre = de != 1 && at is not (1 or 2); if (livre) livres++;
                    bool f = livre && !fis && (at == null || at >= 4); fis |= f;
                    var m = SemanaRegra.Dia(jovens, crescer, de, at, livres, false, false, vesp == 0, f, 2); if (de != 1 && at == 1) vesp++;
                    Ver(m.Length == 3, "três turnos por dia"); n += m.Count(que.Contains);
                }
                return n;
            }
            var cresce = new[] { SemanaRegra.Turno.Individual, SemanaRegra.Turno.Bola }; var soTatica = SemanaRegra.Turno.Tatica;
            Ver(Conta(true, false, new[] { 2, 6 }, cresce) >= 8 && Conta(true, false, new[] { 2, 6 }, soTatica) == 1, "Sub-20 com dois jogos: pelo menos 8 sessões que fazem crescer e uma tática");
            Ver(Conta(false, true, new[] { 6 }, cresce) > Conta(false, false, new[] { 6 }, cresce) && Conta(false, true, new[] { 6 }, soTatica) >= 5, "principal com a tática em dia: mais evolução sem largar a tática");
            Ver(SemanaRegra.Dia(true, false, 1, 3, 0, false, false, true, false, 0)[2] == SemanaRegra.Turno.Descansar, "plantel cansado descansa no dia a seguir ao jogo");
            }
            Ver(PropostaRegra.Decidir(Pedido("Informações", 60)).D == PropostaRegra.Decisao.Esperar, "pedido de informações por quem está para sair não é recusado");
            Ver(PropostaRegra.Decidir(Pedido("Informações", 150)).D == PropostaRegra.Decisao.Rejeitar && PropostaRegra.Decidir(Pedido("Informações", PropostaRegra.SemConta)).D == PropostaRegra.Decisao.Rejeitar, "pedido de informações por quem não está à venda é recusado");
            Ver(PropostaRegra.Decidir(Pedido("Transferência", 60)).D == PropostaRegra.Decisao.Aceitar && PropostaRegra.Decidir(Pedido("Transferência", 100)).D == PropostaRegra.Decisao.Rejeitar && PropostaRegra.Decidir(Pedido("Troca", 60)).D == PropostaRegra.Decisao.Rejeitar, "as outras propostas decidem-se como antes");
            Afinador.CorrigirFotos(740311, new Dictionary<long, string> { [1] = "Meia Intensidade" });
            var ft = L("evolucao.csv").Select(l => l.Split(';')).ToList();
            Ver(ft.Count == 5 && ft.Count(x => x[9] == "Meia Intensidade") == 1 && ft.Single(x => x[9] == "Meia Intensidade") is var u && u[0] == "740311" && u[1] == "1", "a fotografia corrigida é só a desse jogador nesse dia");
            Abrir("50-1", 730000);
            string Eq(string foto, string eq) => foto.Replace(";Equipa;", ";" + eq + ";");
            File.WriteAllLines(Carreira.Arq("evolucao.csv"), new[] { "dia;id;nome;equipe;principal;idade;soma;nota;cond;intensidade;foco;conversa",
                Eq(Foto(729980, 1, 400), "A"), Eq(Foto(729980, 2, 400), "A"), Eq(Foto(729980, 3, 400), "B"), Eq(Foto(729987, 1, 401), "Equipe 1"), Eq(Foto(729987, 2, 401), "Equipe 1"), Eq(Foto(729987, 3, 401), "Equipe 2"), Eq(Foto(729987, 9, 401), "Equipe 3") });
            File.WriteAllLines(Carreira.Arq("eficacia-historico.csv"), new[] { "729987;Equipe 1;X;70", "729987;A;X;71", "729990;Equipe 2;X;60", "729990;Equipe 3;X;50" });
            Ver(Carreira.EmendarNomes() == 5, "emenda as linhas cuja equipa se consegue saber");
            Ver(L("evolucao.csv").Count(l => l.Contains(";A;")) == 4 && L("evolucao.csv").Count(l => l.Contains(";B;")) == 2 && L("evolucao.csv").Count(l => l.Contains(";Equipe 3;")) == 1, "cada jogador na sua equipa; sem certeza fica como estava");
            Ver(L("eficacia-historico.csv").SequenceEqual(new[] { "729987;A;X;70", "729990;B;X;60", "729990;Equipe 3;X;50" }), "histórico da eficácia com nome e sem linhas repetidas");
            Ver(Carreira.EmendarNomes() == 0 && Directory.GetDirectories(Carreira.Pasta, "antes-dos-nomes-*").Length == 1, "segunda vez não muda nada; guardou uma cópia");
            // v1.28.0: tática com lugares vazios
            var tat = Enumerable.Range(0, 11).Select(i => $"{i}\t{16 + i}\t{32 + i}").ToList(); var nove = LugaresRegra.Das(tat).Where(x => x.Indice is not (6 or 10)).ToList();
            Ver(LugaresRegra.MesmaTatica(tat, nove), "dois jogadores que saíram do clube não impedem de reconhecer a tática");
            Ver(!LugaresRegra.MesmaTatica(tat, LugaresRegra.Das(tat)) && !LugaresRegra.MesmaTatica(tat, nove.Take(6).ToList()) && !LugaresRegra.MesmaTatica(new string[0], nove), "completa, quase vazia ou sem leitura anterior: não se completa");
            nove[3] = (nove[3].Indice, 999, nove[3].Sem); Ver(!LugaresRegra.MesmaTatica(tat, nove), "outra tática não se completa com a antiga");
            var cheio = new Dictionary<int, long> { [0] = 5 }; LugaresRegra.Cheio(cheio); Ver(cheio.Count == 11 && cheio[0] == 5 && cheio[10] == 0, "lugares vazios ficam a 0");
            // v1.32.1: as duas táticas em uso, com as posições que o jogo devolveu e os rótulos que o script escreve
            bool Bate(string rot, params long[] pos) => rot.Split(',').Select((x, i) => LugaresRegra.MesmoLugar(x, pos[i])).All(x => x);
            Ver(Bate("Goleiro,Zagueiro,Zagueiro,Zagueiro,Ala direito (sem bola DR),Ala esquerdo (sem bola DL),Meia (sem bola DM),Meia (sem bola DM),Atacante (sem bola AMC),Atacante,Atacante", 1, 16, 16, 16, 32, 64, 1024, 1024, 16384, 16384, 16384), "tática com alas recuados é reconhecida");
            Ver(Bate("Goleiro,Zagueiro,Volante (sem bola DC),Zagueiro,Ala direito,Ala esquerdo,Meia (sem bola DM),Meia,Atacante,Atacante,Atacante", 1, 16, 128, 16, 32, 64, 1024, 1024, 16384, 16384, 16384), "saída com volante e alas recuados é reconhecida");
            Ver(Bate("Ala direito,Ala esquerdo", 256, 512) && !LugaresRegra.MesmoLugar("Ala direito", 16) && !LugaresRegra.MesmoLugar("Zagueiro", 128), "médios-ala continuam a servir e a tática trocada continua recusada");
            // v1.28.0: eficácia lida com reservas no onze (números reais do Girona, 25/12/2027 a 10/01/2028)
            const string E = EficaciaRegra.Entendimento, FB = E + ".InPossessionShape", AD = "NextMatchInformation";
            List<(int, string, int)> H(params (int D, int En, int Fb)[] l) => l.SelectMany(x => new[] { (x.D, E, x.En), (x.D, FB, x.Fb), (x.D, AD, 79) }).ToList();
            Dictionary<string, int> A(int en, int fb) => new() { [E] = en, [FB] = fb, [AD] = 81 };
            var hg = H((338, 86, 90), (345, 88, 85), (353, 86, 95));
            var (us, pq) = EficaciaRegra.Ver(354, A(72, 69), hg, null);
            Ver(us != null && us[E] == 86 && us[FB] == 90 && us[AD] == 81 && pq.Contains("queda brusca"), "queda de um dia para o outro posta de lado; o adversário fica o de hoje");
            Ver(EficaciaRegra.Ver(354, A(84, 80), hg, null).Usar == null && EficaciaRegra.Ver(354, A(84, 80), hg, 9).Usar == null, "descida normal usa-se");
            Ver(EficaciaRegra.Ver(354, A(84, 80), hg, 2) is var rs && rs.Usar[FB] == 90 && rs.Porque.Contains("só 2 habituais"), "com reservas no onze não conta, mesmo sem cair muito");
            var h2 = hg.Concat(H((354, 72, 69), (355, 72, 69))).ToList();
            Ver(EficaciaRegra.Ver(355, A(72, 69), h2, 9).Usar != null && EficaciaRegra.Ver(356, A(72, 69), h2, 9).Usar == null, "uma queda que se mantém é aceite à terceira leitura");
            h2.Add((354, EficaciaRegra.Marca, 2)); h2.Add((355, EficaciaRegra.Marca, 2));
            Ver(EficaciaRegra.Ver(356, A(72, 69), h2, 2).Usar?[E] == 86, "dias de reservas não contam como habituais");
            Ver(EficaciaRegra.Ver(400, A(60, 60), hg, 2).Usar == null && EficaciaRegra.Ver(10, A(60, 60), H(), 2).Usar == null, "sem leituras recentes usa-se a de hoje");
            // v1.28.1: avisos reais de 15/01/2028
            (long?, string) Sn(long c, string t) => (c, t);
            Ver(AusenciaRegra.NaSelecao("2", new[] { Sn(0, "Desejado"), Sn(5, "Ao serviço da selecção do Japão Sub-23. Data estimada de regresso: 24/1/2028") }) == "24/01/2028", "na seleção, com a data de regresso");
            Ver(AusenciaRegra.NaSelecao("2", new (long?, string)[0]) == "1" && AusenciaRegra.NaSelecao("-1", new[] { Sn(5, null) }) == "1", "na seleção sem data");
            Ver(AusenciaRegra.NaSelecao("4", new[] { Sn(32, "Inelegível por ter idade superior") }) == "0" && AusenciaRegra.NaSelecao(null, new (long?, string)[0]) == "0", "a idade nas equipas jovens não tira ninguém do onze");
            // v1.29.2: códigos vistos a 29/01/2028
            Ver(AusenciaRegra.Inscricao(new long?[] { 10, 0 }) == "2" && AusenciaRegra.PorInscrever(new long?[] { 10 }) && AusenciaRegra.Inscricao(new long?[] { 19 }) == "1" && AusenciaRegra.Inscricao(new long?[] { 32, 0, null }) == "0", "com o prazo de inscrição fechado também não joga");
            Ver(AusenciaRegra.PorInscrever(new long?[] { null, 0, 19 }) && !AusenciaRegra.PorInscrever(new long?[] { 32, 1, 5 }) && !AusenciaRegra.PorInscrever(new long?[0]), "quem não está inscrito não joga; idade, suspensão e seleção são outros avisos");
            // v1.30.0: inscrições (folha real da liga a 03/02/2028: 25/25, prazo 02/02, reabre 01/07)
            DateOnly Di(int m, int d) => new(2028, m, d);
            // v1.37.0: mentores pelo profissionalismo, subida do Sub-20 e focos por idade
            Ver(MentoriaRegra.PodeMentor(28, 12, 1, 14) && !MentoriaRegra.PodeMentor(28, 19, 3, 9) && !MentoriaRegra.PodeMentor(23, 19, 3, 18), "mentor: conta o profissionalismo, não o texto");
            Ver(MentoriaRegra.PodeMentor(28, 15, 2, null) && !MentoriaRegra.PodeMentor(28, 14, 3, null), "mentor sem profissionalismo no save: regra antiga");
            Ver(MentoriaRegra.Serve(16, 14, 1, 12, 15, 2) && !MentoriaRegra.Serve(13, 18, 3, 12, 10, 1) && !MentoriaRegra.Serve(18, 10, 3, 9, 14, 1), "mentor tem de puxar o jovem para cima");
            File.WriteAllText(P("plano.txt"), "1\t0.5\t30\t1\n2\t0.4\t20\t0\n3\t0.1\t9\n"); File.WriteAllText(P("personalidade.txt"), "1\t16\nestragada\n2\t8\n");
            PlanoEvolucao.Ler(P("plano.txt")); Ver(PlanoEvolucao.Profissionalismo(1) == null, "profissionalismo de outro elenco não conta");
            PlanoEvolucao.Elenco(new long[] { 1, 2, 3 });
            Ver(PlanoEvolucao.Profissionalismo(1) == 16 && PlanoEvolucao.Profissionalismo(3) == null, "profissionalismo lido do save");
            Ver(PlanoEvolucao.Sobe(1, 0, 7, 2) && !PlanoEvolucao.Sobe(1, 9, 7, 3), "quem já pode jogar sobe sem esperar pela nota, até 3");
            Ver(PlanoEvolucao.Sobe(2, 7.1, 7, 1) && !PlanoEvolucao.Sobe(2, 6.9, 7, 0) && !PlanoEvolucao.Sobe(3, 9, 7, 2) && !PlanoEvolucao.Sobe(99, 9, 7, 0), "os outros sobem pela nota, até 2 e só com margem");
            File.WriteAllText(P("plano.txt"), "1\t0.5\t30\n2\t0.4\t20\n3\t0.1\t9\n"); File.Delete(P("personalidade.txt")); PlanoEvolucao.Ler(P("plano.txt")); PlanoEvolucao.Elenco(new long[] { 1, 2, 3 });
            Ver(!PlanoEvolucao.Pronto(1) && PlanoEvolucao.Profissionalismo(1) == null && PlanoEvolucao.Sobe(1, 7, 7, 0), "ficheiros da versão anterior continuam a servir");
            string[] Hist(string foco, int ganho, int n, int id0) => Enumerable.Range(id0, n).SelectMany(i => new[] { Foto(100, i, 200, foco: foco), Foto(130, i, 200 + ganho, foco: foco) }).ToArray();
            var fo = FocoRegra.Aprender(new[] { Hist("Passe", 3, 30, 1).Concat(Hist("Remate", 0, 30, 100)).Concat(Hist("Raro", 9, 5, 200)).Append("estragada;x") });
            Ver(fo[(1, "Passe")] > 1 && fo[(1, "Passe")] <= 1.15 && fo[(1, "Remate")] < 1 && fo[(1, "Remate")] >= 0.85 && !fo.ContainsKey((1, "Raro")), "foco por idade: puxa pouco e só com 20 casos");
            Ver(FocoRegra.Aprender(new[] { Hist("Passe", 40, 30, 1) }).Count == 0 && FocoRegra.Aprender(Array.Empty<string[]>()).Count == 0, "saltos de leitura não ensinam nada");
            var va = InscricaoRegra.LerValores(new[] { "1\tGuarda A\t1\t140.5\t0", "2\tGuarda B\t1\t136\t1710", "3\tGuarda C\t1\t110\t0", "4\tMédio D\t0\t112\t113", "5\tAvançado E\t0\t125\t0", "6\tAvançado F\t0\t124\t900", "estragada" });
            InscricaoRegra.Folha Fo(int max, DateOnly? prazo, params long[] q) => new("Liga", true, prazo, Di(7, 1), max, q.ToList(), new() { ("Extracomunitários", "3/3 Máx."), ("Campo", "22/23 Máx.") });
            var falta = new List<(long, string)> { (1, "Guarda A"), (5, "Avançado E") };
            var tr = InscricaoRegra.Trocas(new long[] { 1, 5 }, Fo(4, Di(2, 2), 2, 3, 4, 6), va);
            Ver(va.Count == 6 && tr[1].Id == 3 && tr[5].Id == 4, "guarda-redes sai por guarda-redes, campo por campo, o de menor nível");
            Ver(InscricaoRegra.Trocas(new long[] { 5 }, Fo(1, Di(2, 2), 6), va).Count == 0, "não sugere trocar por quem é quase igual");
            Ver(InscricaoRegra.Trocas(new long[] { 5 }, Fo(5, Di(2, 2), 2, 3, 4, 6), va).Count == 0, "com lugar livre ninguém sai");
            string tx = InscricaoRegra.Texto(Fo(4, Di(2, 2), 2, 3, 4, 6), falta, va, Di(2, 2));
            Ver(tx.Contains("ACABA HOJE") && tx.Contains("4/4") && tx.Contains("Guarda A pode entrar por Guarda C") && tx.Contains("Extracomunitários") && !tx.Contains("Campo"), "texto do último dia: " + tx);
            tx = InscricaoRegra.Texto(Fo(4, Di(2, 2), 2, 3, 4, 6), falta, va, Di(2, 3));
            Ver(tx.Contains("já fechou") && tx.Contains("01/07/2028") && !tx.Contains("pode entrar"), "o jogo diz aberta, mas o prazo passou: " + tx);
            Ver(InscricaoRegra.Texto(Fo(4, Di(2, 2), 1, 5), falta, va, Di(2, 2)) == "", "todos inscritos, sem aviso");
            Ver(InscricaoRegra.Avisar("a", "", Di(1, 5), null, Di(2, 2)) && !InscricaoRegra.Avisar("a", "a", Di(1, 6), Di(1, 5), Di(2, 2)) && InscricaoRegra.Avisar("a", "a", Di(1, 12), Di(1, 5), Di(2, 2)), "avisa quando aparece e volta a avisar ao fim de 7 dias");
            Ver(InscricaoRegra.Avisar("a", "a", Di(1, 30), Di(1, 29), Di(2, 2)) && !InscricaoRegra.Avisar("a", "a", Di(1, 30), Di(1, 30), Di(2, 2)) && InscricaoRegra.Avisar("ab", "a", Di(1, 30), Di(1, 30), Di(2, 2)), "nos últimos três dias avisa uma vez por dia");
            Ver(!InscricaoRegra.Avisar("a", "a", Di(2, 20), Di(2, 3), null) && !InscricaoRegra.Avisar("", "a", Di(1, 5), null, Di(2, 2)), "com o prazo fechado não repete; sem ninguém não avisa");
            // v1.29.0: plano de evolução
            string pe = Path.Combine(Plugin.Pasta, "evolucao-prioridade.txt");
            PlanoEvolucao.Ler(pe); PlanoEvolucao.Elenco(new long[] { 1, 2, 3 });
            Ver(!PlanoEvolucao.Conhecido && PlanoEvolucao.Merece(1), "sem plano, a promoção fica como antes");
            File.WriteAllText(pe, "1\t0.500\t40\n2\t0.000\t10\n3\t0.100\t20\nestragada\n"); PlanoEvolucao.Ler(pe); PlanoEvolucao.Elenco(new long[] { 1, 8, 9 });
            Ver(!PlanoEvolucao.Conhecido && PlanoEvolucao.Falta(1) == 0 && PlanoEvolucao.Merece(8), "plano de outra carreira não conta");
            PlanoEvolucao.Elenco(new long[] { 1, 2, 3, 4 }); PlanoEvolucao.Elenco(new long[] { 7 });
            Ver(PlanoEvolucao.Falta(1) == 40 && PlanoEvolucao.Merece(2) && !PlanoEvolucao.Merece(4), "com plano, só se promove quem ainda pode crescer");
            // v1.33.0: semana presa à segunda-feira. 12/01/2026 é segunda
            int S(int d, int m = 1) => new DateOnly(2026, m, d).DayNumber;
            Ver(CicloRegra.Vence(S(14), S(19), 7) && !CicloRegra.Vence(S(14), S(18), 7), "ciclo de quarta: o seguinte volta à segunda, não à quarta");
            Ver(!CicloRegra.Vence(S(16), S(19), 7) && CicloRegra.Vence(S(16), S(20), 7) && CicloRegra.Vence(S(20), S(26), 7), "nunca dois ciclos colados, e depois acerta o passo");
            Ver(!CicloRegra.Vence(S(12), S(18), 7) && CicloRegra.Vence(S(12), S(19), 7) && !CicloRegra.Vence(S(12), S(19), 14) && CicloRegra.Vence(0, S(15), 7), "segunda a segunda; outro intervalo escolhido mantém-se");
            Ver(CicloRegra.Faltam(S(14), S(15), 7) == 4 && CicloRegra.Faltam(S(12), S(19), 7) == 0, "dias que faltam pela mesma regra");
            Ver(CicloRegra.ConversaCedo(4, 7) && !CicloRegra.ConversaCedo(5, 7) && CicloRegra.ConversaCedo(9, 10), "conversa não perde uma semana quando o ciclo volta à segunda");
            Ver(Fisio.TetoRisco(385) == 1 && Fisio.TetoRisco(275) == 2 && Fisio.TetoRisco(194) == 3 && Fisio.TetoRisco(84) == 3 && Fisio.TetoRisco(null) == 3, "risco lido na escala do jogo limita a intensidade");
            Ver(LugaresRegra.BancoServe(true, false, true) && !LugaresRegra.BancoServe(true, false, false) && !LugaresRegra.BancoServe(false, true, true), "banco vazio só pelo caminho provado");
            Ver(string.Join(",", LugaresRegra.Destinos(new() { [0] = 1 }, new long[] { 8, 9 }, 2)) == "11,12" && string.Join(",", LugaresRegra.Destinos(new() { [0] = 1, [11] = 8, [12] = 7 }, new long[] { 8, 9 }, 2)) == "12", "banco vazio enche do primeiro lugar; com gente, entra por quem sobra");
            Ver(string.Join(",", LugaresRegra.Destinos(new() { [0] = 1, [11] = 8, [13] = 7 }, new long[] { 8, 9, 7 }, 3)) == "12", "o lugar de quem foi vendido também se enche");
            Ver(AusenciaRegra.Inelegivel(new long?[] { null, 91 }) && !AusenciaRegra.Inelegivel(new long?[] { 32, 19, 5, 0, null }), "emprestado pelo adversário não joga; a idade nas equipas jovens não conta");
            Ver(AusenciaRegra.TesteFisico(new[] { "Est", "TF" }) && !AusenciaRegra.TesteFisico(new[] { "Est", null }), "sigla TF");
            var li = InscricaoRegra.NosLivres(new long[] { 1, 5, 6 }, Fo(5, Di(2, 2), 2, 3, 4), va);
            Ver(li.Count == 2 && li[0].Id == 1 && li[1].Id == 5, "os lugares livres são para os de maior nível");
            // v1.34.0: substituições durante a partida
            Ver(SubstituicaoRegra.Minuto("38:22") == 38 && SubstituicaoRegra.Minuto("90:00 +2:10") == 90 && SubstituicaoRegra.Minuto(null) == -1 && SubstituicaoRegra.Minuto("?") == -1, "minuto do relógio");
            Ver(SubstituicaoRegra.Qual("HalfTime", 45) == SubstituicaoRegra.Janela.Intervalo && SubstituicaoRegra.Qual("FirstHalf", 60) == SubstituicaoRegra.Janela.Nenhuma && SubstituicaoRegra.Qual("SecondHalf", 54) == SubstituicaoRegra.Janela.Nenhuma
                && SubstituicaoRegra.Qual("SecondHalf", 55) == SubstituicaoRegra.Janela.Cedo && SubstituicaoRegra.Qual("SecondHalf", 70) == SubstituicaoRegra.Janela.Tarde && SubstituicaoRegra.Qual("SecondHalf", 85) == SubstituicaoRegra.Janela.Fim, "janelas de troca");
            Ver(SubstituicaoRegra.Quantas(SubstituicaoRegra.Janela.Cedo, 1) == 0 && SubstituicaoRegra.Quantas(SubstituicaoRegra.Janela.Fim, 1) == 1 && SubstituicaoRegra.Quantas(SubstituicaoRegra.Janela.Intervalo, 5) == 2, "guarda uma troca para uma lsaão até aos 80");
            Ver(Math.Abs(SubstituicaoRegra.NoFim(96, 80, 0, 45) - 64) < .01 && SubstituicaoRegra.NoFim(96, 95, 60, 65) == 95 && SubstituicaoRegra.NoFim(90, 70, 0, 92) == 70, "condição prevista no fim");
            var niv = new Dictionary<(long, int), double> { [(1, 0)] = 130, [(2, 4)] = 127, [(3, 6)] = 125, [(4, 9)] = 135, [(20, 0)] = 95, [(20, 4)] = 10, [(21, 4)] = 113, [(21, 6)] = 90, [(21, 9)] = 60, [(22, 6)] = 120, [(22, 4)] = 80, [(22, 9)] = 100 };
            Func<long, int, double?> vl = (id, k) => niv.TryGetValue((id, k), out var x) ? x : null; Func<long, int?> ini = id => 96;
            var bc = new List<SubstituicaoRegra.Suplente> { new(20, "Reserva GR", 100), new(21, "Pedro Milans", 98), new(22, "Charles", 95) };
            SubstituicaoRegra.Titular Ti(int k, long id, int c, double n = 7, bool am = false, bool le = false, int en = 0) => new(k, id, "Jogador " + id, c, n, am, le, en);
            var cansados = new[] { Ti(0, 1, 60), Ti(4, 2, 72), Ti(6, 3, 74), Ti(9, 4, 90) };
            var trc = SubstituicaoRegra.Sugerir(SubstituicaoRegra.Janela.Intervalo, 45, 2, 5, cansados, bc, vl, ini, 60);
            Ver(trc.Count == 2 && trc[0].Sai.Id == 2 && trc[0].Entra.Id == 21 && trc[1].Sai.Id == 3 && trc[1].Entra.Id == 22, "sai o mais cansado, entra quem serve naquele lugar, e o guarda-redes fica");
            Ver(SubstituicaoRegra.Sugerir(SubstituicaoRegra.Janela.Nenhuma, 30, 0, 5, cansados, bc, vl, ini, 60).Count == 0 && SubstituicaoRegra.Sugerir(SubstituicaoRegra.Janela.Cedo, 58, 0, 0, cansados, bc, vl, ini, 60).Count == 0, "fora da janela ou sem trocas, nada");
            Ver(SubstituicaoRegra.Sugerir(SubstituicaoRegra.Janela.Cedo, 58, 0, 5, new[] { Ti(4, 2, 92), Ti(6, 3, 91) }, bc, vl, ini, 60).Count == 0, "equipa fresca e a render: não inventa trocas");
            var lsa = SubstituicaoRegra.Sugerir(SubstituicaoRegra.Janela.Nenhuma, 12, 0, 5, new[] { Ti(0, 1, 95, le: true), Ti(6, 3, 74) }, bc, vl, ini, 60);
            Ver(lsa.Count == 1 && lsa[0].Sai.Id == 1 && lsa[0].Entra.Id == 20, "lsaão avisa em qualquer minuto, até do guarda-redes");
            Ver(SubstituicaoRegra.Sugerir(SubstituicaoRegra.Janela.Cedo, 60, 0, 3, new[] { Ti(6, 3, 60, en: 46) }, bc, vl, ini, 60).Count == 0, "quem entrou agora não volta a sair");
            Ver(SubstituicaoRegra.Sugerir(SubstituicaoRegra.Janela.Cedo, 60, 0, 5, new[] { Ti(9, 4, 78) }, bc, vl, ini, 60).Count == 0, "não troca o melhor por alguém muito pior");
            var fraco = SubstituicaoRegra.Sugerir(SubstituicaoRegra.Janela.Cedo, 60, -1, 5, new[] { Ti(6, 3, 90, 6.0, true) }, bc, vl, ini, 60);
            Ver(fraco.Count == 1 && fraco[0].Porque.Contains("amarelo") && fraco[0].Porque.Contains("nota 6.0") && SubstituicaoRegra.Texto(fraco).Contains("entra Charles"), "nota baixa com amarelo também sai: " + (fraco.Count > 0 ? SubstituicaoRegra.Texto(fraco) : "nada"));
            Ver(SubstituicaoRegra.Feitas(new[] { 46, 46, 0, 64, 64, 78 }) == (5, 2), "o intervalo não gasta paragem");
            Ver(SubstituicaoRegra.Ler("7\tNome\t" + string.Join("\t", Enumerable.Repeat("1.5", 11)), out long sid, out _, out var sn) && sid == 7 && sn[10] == 1.5 && !SubstituicaoRegra.Ler("7\tNome\t1", out _, out _, out _) && !SubstituicaoRegra.Ler(null, out _, out _, out _), "tabela de níveis por lugar");
            // v1.35.1: a partida de 28/01/2026 tal como o plugin a leu; antes o banco vinha vazio e nunca havia troca
            {
                var linhasJ = // id, lugar, condição, nota, papel, entrou, saiu, 11 níveis
                    "16864973 0 96 7.09 titular 0 0 132.1 54.8 36.8 54.8 54.0 53.7 35.0 35.0 32.1 32.1 29.7|17351715 1 72 6.80 titular 0 0 8.7 92.1 26.2 92.1 24.8 24.8 5.1 5.1 4.6 4.6 4.6|17068964 2 74 7.23 titular 0 0 40.8 127.8 129.9 127.8 60.6 60.3 128.2 128.2 37.3 37.3 36.6|16862716 3 75 6.66 titular 0 0 43.6 133.7 69.6 133.7 65.3 65.0 47.2 47.2 41.6 41.6 41.2|16866678 4 67 6.82 titular 0 0 40.3 52.9 36.9 52.9 128.1 60.9 90.9 90.9 51.2 37.7 37.0|16867949 5 76 7.41 titular 0 0 40.7 56.2 63.8 56.2 62.9 129.6 73.7 73.7 39.3 54.3 38.3|17141066 6 63 6.67 titular 0 0 41.4 54.1 105.3 54.1 60.7 60.4 129.0 129.0 55.4 47.9 60.5|16864273 7 73 7.68 titular 0 0 34.5 48.5 99.5 48.5 55.1 54.9 123.6 123.6 55.0 50.5 56.9|16866122 8 67 7.38 titular 0 0 47.5 59.3 41.6 59.3 64.4 64.1 43.0 43.0 135.6 135.6 114.3|16912611 9 74 7.08 titular 0 0 43.6 53.4 36.2 53.4 61.7 61.5 62.8 62.8 132.9 135.9 136.3|17212223 10 76 6.37 titular 0 0 27.1 44.3 25.0 44.3 44.6 44.5 24.9 24.9 93.1 93.1 93.8|17170779 -1 100 0.00 suplente 0 0 94.6 18.5 -0.7 18.5 15.1 15.1 -1.7 -1.7 -5.6 -5.6 -6.2|16848796 -1 95 0.00 suplente 0 0 30.7 118.0 119.7 118.0 48.1 68.9 111.7 111.7 26.6 26.6 26.6|16837861 -1 89 0.00 suplente 0 0 34.3 50.1 32.6 50.1 55.4 122.3 33.5 33.5 32.2 32.2 31.8|16912502 -1 85 0.00 suplente 0 0 29.9 39.3 80.1 39.3 69.5 69.4 108.6 108.6 117.1 117.1 118.5|16863192 -1 92 0.00 suplente 0 0 40.3 131.1 63.9 131.1 56.8 56.5 38.8 38.8 35.0 35.0 34.9|16863074 -1 95 0.00 suplente 0 0 31.9 41.7 25.1 41.7 50.9 50.7 92.8 92.8 113.2 113.2 113.9|16863178 -1 95 0.00 suplente 0 0 31.8 47.1 96.3 47.1 51.3 51.1 118.8 118.8 47.7 47.7 68.1|17020819 -1 95 0.00 suplente 0 0 25.4 36.2 20.1 36.2 113.2 46.1 23.3 23.3 43.3 23.8 33.5|16864736 -1 95 0.00 suplente 0 0 39.6 66.7 111.4 66.7 60.1 77.9 127.7 127.7 37.3 37.3 52.4|17194181 -1 100 0.00 suplente 0 0 36.8 45.2 29.7 45.2 56.3 56.1 33.6 33.6 116.4 116.4 95.5|16865712 -1 98 0.00 suplente 0 0 33.6 53.3 100.8 53.3 52.4 52.2 120.9 120.9 31.0 31.0 31.4"
                    .Split('|').Select(x => x.Split(' ')).ToList();
                double D(string x) => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture);
                var nivJ = linhasJ.ToDictionary(x => long.Parse(x[0]), x => x.Skip(7).Select(D).ToArray());
                var papeis = linhasJ.Select(x => (L: x, P: SubstituicaoRegra.Onde(int.Parse(x[1]), x[4] == "suplente", int.Parse(x[5]), int.Parse(x[6]), false))).ToList();
                var onzeJ = papeis.Where(x => x.P == SubstituicaoRegra.Papel.Campo).Select(x => new SubstituicaoRegra.Titular(int.Parse(x.L[1]), long.Parse(x.L[0]), x.L[0], int.Parse(x.L[2]), D(x.L[3]), false, false, 0)).ToList();
                var bancoJ = papeis.Where(x => x.P == SubstituicaoRegra.Papel.Banco).Select(x => new SubstituicaoRegra.Suplente(long.Parse(x.L[0]), x.L[0], int.Parse(x.L[2]))).ToList();
                var trocasJ = SubstituicaoRegra.Sugerir(SubstituicaoRegra.Janela.Tarde, 70, 1, 5, onzeJ, bancoJ, (i, k) => nivJ[i][k], i => 95, 70);
                var fazJ = SubstituicaoRegra.Separar(trocasJ, onzeJ.Count, 5, 3, SubstituicaoRegra.Janela.Tarde, 1, (i, k) => nivJ[i][k]).Fazer;
                foreach (var t in trocasJ) Console.WriteLine($"     28/01 aos 70': sai {t.Sai.Id} (lugar {t.Sai.Lugar}, condição {t.Sai.Condicao}, nota {t.Sai.Nota}), entra {t.Entra.Id}, {t.Porque}, sozinho={fazJ.Contains(t)}");
                Ver(onzeJ.Count == 11 && bancoJ.Count == 11 && fazJ.Count > 0, "partida de 28/01: 11 em campo, 11 no banco e há trocas a fazer");
                Ver(SubstituicaoRegra.Onde(-1, true, 60, 80, false) == SubstituicaoRegra.Papel.Fora && SubstituicaoRegra.Onde(-1, false, 0, 58, false) == SubstituicaoRegra.Papel.Fora && SubstituicaoRegra.Onde(4, true, 60, 0, false) == SubstituicaoRegra.Papel.Campo && SubstituicaoRegra.Onde(4, false, 0, 0, true) == SubstituicaoRegra.Papel.Fora, "quem já saiu ou foi expulso não volta ao banco");
            }
            // v1.35.0: trocas feitas pelo plugin
            var dois = SubstituicaoRegra.Sugerir(SubstituicaoRegra.Janela.Cedo, 58, 1, 5, new[] { Ti(4, 2, 72), Ti(6, 3, 74, 7.9) }, bc, vl, ini, 75);
            var (faz, so) = SubstituicaoRegra.Separar(dois, 11, 5, 3, SubstituicaoRegra.Janela.Cedo, 1, vl);
            Ver(dois.Count == 2 && faz.Count == 1 && faz[0].Sai.Id == 2 && so.Count == 1 && so[0].Sai.Id == 3, "quem está a decidir o jogo fica para o treinador");
            Ver(SubstituicaoRegra.Separar(dois, 10, 5, 3, SubstituicaoRegra.Janela.Cedo, 1, vl).Fazer.Count == 0 && SubstituicaoRegra.Separar(dois, 11, null, 3, SubstituicaoRegra.Janela.Cedo, 1, vl).Fazer.Count == 0
                && SubstituicaoRegra.Separar(dois, 11, 5, 0, SubstituicaoRegra.Janela.Cedo, 1, vl).Fazer.Count == 0 && SubstituicaoRegra.Separar(dois, 11, 5, 0, SubstituicaoRegra.Janela.Intervalo, 1, vl).Fazer.Count == 1, "sem dados completos ou sem paragens, só avisa");
            Ver(SubstituicaoRegra.Esperado(new Dictionary<int, long> { [4] = 2 }, faz) == null, "sem os 11 lugares não há onze esperado");
            var an = Enumerable.Range(0, 11).ToDictionary(i => i, i => (long)(100 + i)); an[4] = 2; var de = new Dictionary<int, long>(an) { [4] = 21 }; var mau = new Dictionary<int, long>(de) { [7] = 999 };
            Ver(SubstituicaoRegra.Esperado(an, faz)[4] == faz[0].Entra.Id && SubstituicaoRegra.Esperado(an, faz).Count == 11 && SubstituicaoRegra.Esperado(de, faz) == null, "o onze esperado troca só quem sai");
            // v1.35.2: o que o jogo respondeu contra o FLA em 01/02/2026
            var qr = SubstituicaoRegra.Esperado(an, faz); Dictionary<int, long> Sem(Dictionary<int, long> x, params int[] f) => x.Where(y => !f.Contains(y.Key)).ToDictionary(y => y.Key, y => y.Value);
            Ver(SubstituicaoRegra.Serve(qr, de, new[] { 4 }) && SubstituicaoRegra.Serve(qr, Sem(de, 4), new[] { 4 }), "confirma com o lugar trocado certo ou vazio");
            Ver(!SubstituicaoRegra.Serve(qr, an, new[] { 4 }) && !SubstituicaoRegra.Serve(qr, mau, new[] { 4 }) && !SubstituicaoRegra.Serve(qr, Sem(de, 4, 7), new[] { 4 }) && !SubstituicaoRegra.Serve(qr, new Dictionary<int, long>(), new[] { 4 }), "não confirma se quem sai ainda lá está, se mudou outro ou se falta um lugar sem troca");
            Ver(SubstituicaoRegra.Serve(an, Sem(an, 6, 7, 10), new[] { 6, 7, 10 }) && !SubstituicaoRegra.Serve(an, Sem(an, 6, 7, 10), new[] { 6, 7 }), "antes da segunda ronda: 8 lugares lidos com 3 trocas feitas");
            Ver(Afinador.Plausivel(5, 7) && Afinador.Plausivel(-8, 7) && !Afinador.Plausivel(23, 7) && Afinador.Plausivel(18, 30), "salto de atributos que não é treino");
            Ver(Avisos.Count == 0, "sem avisos: " + string.Join("; ", Avisos));
            PartidasReais(); FalhasSilenciosas(); AvisosDosScripts(); SemErrosCalados();

            Directory.Delete(Plugin.Pasta, true);
            Console.WriteLine($"{feitos - falhas} de {feitos} testes passaram");
            return falhas == 0 ? 0 : 1;
        }

        /// v1.35.5: repete as partidas lidas no jogo; o banco vazio da 1.35.0 teria sido apanhado aqui.
        static void PartidasReais()
        {
            var mal = new List<string>();
            foreach (var p in Leituras.Partidas)
            {
                var b = p.Split('|'); var cab = b[0].Split(' ');
                var l = b.Skip(1).Select(x => x.Split(' ')).Select(x => (Lugar: int.Parse(x[1]), Cond: int.Parse(x[2]), Lesao: x[8] == "1",
                    Papel: SubstituicaoRegra.Onde(int.Parse(x[1]), x[4] == "1", int.Parse(x[5]), int.Parse(x[6]), x[7] == "1"))).ToList();
                var campo = l.Where(x => x.Papel == SubstituicaoRegra.Papel.Campo).ToList();
                int banco = l.Count(x => x.Papel == SubstituicaoRegra.Papel.Banco && !x.Lesao && x.Cond >= 0);
                if (campo.Count != int.Parse(cab[3]) || banco != int.Parse(cab[4]) || banco == 0 || campo.Select(x => x.Lugar).Distinct().Count() != campo.Count || campo.Any(x => x.Lugar is < 0 or > 10)
                    || SubstituicaoRegra.Qual(cab[0], int.Parse(cab[1])) == SubstituicaoRegra.Janela.Nenhuma) mal.Add($"{b[0]}: {campo.Count} em campo, {banco} no banco");
            }
            Ver(Leituras.Partidas.Length >= 10 && mal.Count == 0, $"{Leituras.Partidas.Length} leituras reais de partidas: " + (mal.Count == 0 ? "onze, banco e janela certos" : string.Join("; ", mal)));
        }

        static void FalhasSilenciosas()
        {
            Avisos.Clear();
            string f = P("memoria.txt"); File.WriteAllLines(f, new[] { "1;10", "2;20" });
            int Ler(out bool ok) { int n = 0; ok = Falhas.LerMemoria("memória", f, t => n = t.Length); return n; }
            Ver(Ler(out bool bem) == 2 && bem && Falhas.Resumo() == "" && Falhas.PorAvisar() == null, "leitura boa não faz barulho");
            using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Ver(Ler(out bem) == 0 && !bem && Falhas.Resumo().Contains("ler memória"), "memória presa: diz que falhou em vez de parecer vazia");
                Ler(out _); Ver(Avisos.Count == 1, "a mesma falha repetida só vai uma vez para o log");
            }
            Ver(!Falhas.GravarMemoria("memória", f, new[] { "9;99" }) && File.ReadAllLines(f).Length == 2, "não grava por cima de uma memória que não leu");
            Ver(Falhas.PorAvisar().Contains("ler memória") && Falhas.PorAvisar() == null, "falha grave avisa no ecrã uma vez");
            Ver(Ler(out bem) == 2 && bem && Falhas.GravarMemoria("memória", f, new[] { "9;99" }) && File.ReadAllText(f).Trim() == "9;99" && !File.Exists(f + ".novo") && Falhas.Resumo() == "", "lida outra vez, volta a gravar e o painel fica limpo");
            var aud = Falhas.ParaAuditoria(); Ver(aud.Count == 2 && aud.All(x => x.StartsWith("[GRAVE]")) && Falhas.ParaAuditoria().Count == 0, "a auditoria recebe o que falhou, mesmo já resolvido");
            Ver(Falhas.LerMemoria("outra", P("nao-existe.txt"), _ => throw new Exception()) && Falhas.GravarMemoria("outra", P("nao-existe.txt"), new[] { "1" }), "ficheiro que ainda não existe não é falha");
            Ver(!Falhas.LerMemoria("estragada", f, _ => throw new FormatException("linha má")) && !Falhas.GravarMemoria("estragada", f, new[] { "" }) && File.ReadAllText(f).Trim() == "9;99", "memória estragada também fica guardada");
        }

        static void AvisosDosScripts()
        {
            Falhas.ParaAuditoria();
            Falhas.DoScript("diretor.txt", new[] { "DIRETOR", "AVISO: não li as contas", "AVISO: outra" });
            Ver(Falhas.Resumo().Contains("diretor.txt") && Falhas.ParaAuditoria().Single().Contains("não li as contas; outra"), "aviso de um script chega ao painel e à auditoria");
            Falhas.DoScript("diretor.txt", new[] { "DIRETOR" }); Ver(Falhas.Resumo() == "" || !Falhas.Resumo().Contains("diretor.txt"), "relatório seguinte sem avisos limpa o painel");
            Falhas.PorAvisar(); Falhas.DoScript("diretor.txt", new string[0], "ERRO no relatório do diretor: x");
            Ver(Falhas.PorAvisar() == "conta de diretor.txt" && Falhas.ParaAuditoria().Any(x => x.StartsWith("[GRAVE]") && x.Contains("relatório do diretor")), "relatório do diretor parado a meio avisa no ecrã (17/03/2026: só ficava no log)");
            Falhas.DoScript("diretor.txt", new[] { "DIRETOR" });
            string f = P("plano.txt"); File.WriteAllLines(f, new[] { "1\t0.5\t10", "2\t0.5\t0", "3\t0.5\t8" });
            PlanoEvolucao.Ler(f); PlanoEvolucao.Elenco(new long[] { 1, 2, 3 }); bool antes = PlanoEvolucao.Conhecido;
            using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None)) PlanoEvolucao.Ler(f);
            Ver(antes && !PlanoEvolucao.Conhecido && Falhas.Resumo().Contains("plano de evolução"), "plano de evolução preso: diz que não o leu");
        }

        /// Apanhar o erro e devolver null, 0 ou false sem o dizer é o mesmo que calar: também precisa do motivo.
        static List<string> Calados(string s)
        {
            var mal = new List<string>();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(s, @"\bcatch\b\s*(?:\(\s*[\w.]+\s*(\w+)?\s*\))?\s*(?:when[^{]*)?\{"))
            {
                int i = m.Index + m.Length, fundo = 1;
                while (i < s.Length && fundo > 0) { if (s[i] == '{') fundo++; else if (s[i] == '}') fundo--; i++; }
                string corpo = s.Substring(m.Index + m.Length, i - m.Index - m.Length), nome = m.Groups[1].Value;
                if (corpo.Contains("Falhas.") || nome != "" && System.Text.RegularExpressions.Regex.IsMatch(corpo, @"\b" + nome + @"\b")) continue;
                int fim = s.IndexOf('\n', i); if (!s.Substring(m.Index, (fim < 0 ? s.Length : fim) - m.Index).Contains("// sem aviso: ")) mal.Add((s.Take(m.Index).Count(c => c == '\n') + 1).ToString());
            }
            return mal;
        }

        /// Um catch vazio só passa com o motivo escrito na mesma linha: "// sem aviso: ...".
        static void SemErrosCalados([System.Runtime.CompilerServices.CallerFilePath] string aqui = "")
        {
            var fontes = Directory.GetFiles(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(aqui), "..")), "*.cs");
            var mal = new List<string>();
            foreach (var f in fontes) mal.AddRange(Calados(File.ReadAllText(f)).Select(l => $"{Path.GetFileName(f)}:{l}"));
            Ver(Calados("try { } catch { return 0; }").Count == 1 && Calados("try { } catch (Exception e) { return null; }").Count == 1 && Calados("try { } catch (IOException) { x.Clear(); }").Count == 1
                && Calados("try { } catch (Exception e) { Log(e.Message); return 0; }").Count == 0 && Calados("try { } catch { return 0; } // sem aviso: porque sim").Count == 0, "a procura apanha os que devolvem nada ou zero");
            Ver(fontes.Length > 30 && mal.Count == 0, $"nenhum erro calado sem motivo em {fontes.Length} ficheiros: " + string.Join(", ", mal));
        }

        static Afinador.Foto F(int dia, int id, int soma) => new() { Dia = dia, Id = id, Nome = "Jogador", Equipe = "Equipa", Principal = true, Idade = 20, Soma = soma, Nota = 7, Cond = 95, Intens = "Intensidade Normal", Foco = "Passe" };
        static bool Abrir(string chave, int dia) { Carreira.Ver(chave, dia, out _); return Carreira.Ver(chave, dia, out var p) && p; }

        /// dotnet run -- <cópia da pasta TreinoVaz> <dia>: mostra o que a passagem para a 1.25.0 faria aos dados reais.
        static int Reais(string pasta, int dia)
        {
            Plugin.Pasta = pasta; var c = new Config(); Abrir("ensaio", dia);
            int nomes = Carreira.EmendarNomes(); Console.WriteLine($"nomes emendados: {nomes}; teste anulado: {Carregar(c, dia)}; elogiar {c.ElogiarAPartir}; dupla {c.CondicaoMinimaDupla}");
            foreach (var f in Directory.GetFiles(Carreira.Pasta)) { string a = Path.Combine(pasta, Path.GetFileName(f)); Console.WriteLine($"{Path.GetFileName(f)}: {File.ReadLines(a).Count()} -> {File.ReadLines(f).Count()} linhas"); }
            Console.WriteLine(string.Join(", ", Afinador.PesoFoco.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value:0.00}")));
            return 0;
        }
    }
}
