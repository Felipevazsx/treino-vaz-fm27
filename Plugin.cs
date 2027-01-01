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

[BepInPlugin("vaz.fm27.treino", "Treino Vaz", "1.37.0")]
public class Plugin : BasePlugin
{
    internal static new ManualLogSource Log;
    internal static Config Cfg = new();
    internal static string Pasta;

    internal static bool AnteciparOnze = true, InstruirRival = true, EscalarSozinho = true, ResponderPropostas = true;
    internal static int DiasDiretor = 7;
    static (double, double, int, int, int) afinaveis;

    /// v1.25.0: a carreira mudou (ou o save voltou atrás): esquece tudo o que estava em memória e lê a pasta dela.
    internal static void CarregarCarreira(int hoje)
    {
        Memoria.Esquecer(); MemoriaDias.Esquecer(); Evolucao.Esquecer(); Leitor.Esquecer(); Afinador.Esquecer(); Experimentador.Esquecer(); Auditor.Esquecer();
        Cfg.Afinaveis = afinaveis;
        try { Carreira.EmendarNomes(); } catch (Exception e) { Log.LogWarning("[Treino] nomes das equipas: " + e.Message); }
        if (Cfg.Afinar)
        {
            Afinador.Carregar(Cfg); Experimentador.Carregar(); Afinador.AprenderOutras();
            if (Experimentador.Acertar(hoje, Cfg)) { Afinador.RefazerPesos(); Afinador.Salvar(Cfg); }
        }
        Log.LogInfo($"[Treino] carreira {Carreira.Chave} aberta em {DateOnly.FromDayNumber(hoje):dd/MM/yyyy}");
    }
    public override void Load()
    {
        Log = base.Log;
        Pasta = Path.Combine(Paths.BepInExRootPath, "TreinoVaz");
        Directory.CreateDirectory(Pasta);
        Leitor.Paralelo = Config.Bind("Velocidade", "JogadoresAoMesmoTempo", 6, "v1.9.0: quantos jogadores são lidos ao mesmo tempo (1 = como antes; máx. 12). Baixa se o jogo engasgar durante o ciclo.").Value;
        Contratacoes.Python = Config.Bind("Contratacoes", "Python", Contratacoes.Python, "Python do Tactics Lab, usado para ler o save.").Value;
        Contratacoes.Script = Config.Bind("Contratacoes", "Script", Contratacoes.Script, "Script que lê o último save e sugere contratações para a tática ativa.").Value;
        InstruirRival = Config.Bind("Escalacao", "InstrucoesAoAdversario", true, "v1.15.0: depois de pôr o onze, dá também as instruções ao adversário (só preenche as caixas vazias).").Value;
        AnteciparOnze = Config.Bind("Escalacao", "AnteciparOnze", true, "v1.14.0: calcula o onze em segundo plano sempre que o jogo grava, para o botão ser quase imediato.").Value;
        ResponderPropostas = Config.Bind("Propostas", "Responder", true, "v1.22.0: responde sozinho a todas as propostas por jogadores teus, com os mínimos calculados pelo diretor (propostas-minimos.txt).").Value;
        EscalarSozinho = Config.Bind("Escalacao", "EscalarSozinho", true, "v1.17.0: no dia da partida (dados ao vivo) e quando o jogo grava, põe sozinho o onze, o banco e as instruções ao adversário (uma vez por dia de jogo; nunca durante uma partida).").Value;
        Substituicoes.Ligado = Config.Bind("Partida", "AvisarSubstituicoes", true, "v1.34.0: durante a partida avisa quem tirar e quem pôr (intervalo, 55, 68 e 80 minutos, e logo que alguém se lesione). Só avisa, não troca ninguém.").Value;
        Substituicoes.Sozinho = Config.Bind("Partida", "TrocarSozinho", true, "v1.35.0: faz sozinho as substituições que são claras e avisa. Com false volta a só avisar.").Value;
        Substituicoes.Limite = Config.Bind("Partida", "CondicaoNoFim", 70, "v1.34.0: condição prevista para o fim do jogo (%) abaixo da qual o jogador entra na lista para sair.").Value;
        DiasDiretor = Config.Bind("Diretor", "IntervaloDias", 7, "v1.16.0: dias de jogo entre relatórios do diretor (corre em segundo plano quando gravas; 0 = desligado).").Value;
        Diretor.Script = Config.Bind("Diretor", "Script", Diretor.Script, "v1.16.0: script que lê o save e escreve o relatório do diretor e da equipa técnica.").Value;
        Escalacao.Script = Config.Bind("Escalacao", "Script", Escalacao.Script, "v1.12.0: script que lê o último save e sugere o onze e o banco.").Value;
        Cfg.IdadeMaxDupla = Config.Bind("Intensidade", "IdadeMaximaDupla", 23, "Até esta idade, com risco baixo e boa condição, treina em Dupla Intensidade.").Value;
        Cfg.CondicaoMinimaDupla = Config.Bind("Intensidade", "CondicaoMinimaDupla", 90, "Condição física mínima (%) para Dupla Intensidade.").Value;
        Cfg.CondicaoMinimaNormal = Config.Bind("Intensidade", "CondicaoMinimaNormal", 85, "Abaixo desta condição (%) o jogador vai para Meia Intensidade.").Value;
        Cfg.MexerIntensidade = Config.Bind("Intensidade", "GerirIntensidade", true, "Fisioterapeuta primeiro (pede Meia → Meia; pede Normal → nunca Dupla); jovens em forma em Dupla; cansados em Meia; veteranos (31+) em Normal. Limites afinados sozinhos.").Value;
        Cfg.FuncoesEvolucao = Config.Bind("Funcoes", "FuncaoParaEvoluir", true, "v1.6.0: escolhe a função de treino com mais espaço para crescer (catálogo lido do jogo) e põe até 3 aprendizes em posições da tática com pouca profundidade.").Value;
        Evolucao.CarregarDoDisco();
        Cfg.MexerFuncoes = Config.Bind("Funcoes", "TreinarFuncoesDaTatica", false, "Treina cada jogador na função (com e sem bola) que ele faz na tática ativa; reservas na função do lugar mais parecido.").Value;
        Cfg.Conversas = Config.Bind("Conversas", "ElogiarECriticar", true, "No APLICAR, elogia/critica o treino de quem merece (nota de treino e evolução).").Value;
        Cfg.CriticarEvolucao = Config.Bind("Conversas", "CriticarEvolucao", false, "Criticar quem tem muitos atributos caindo no relatório (desligado: a lista de quedas do jogo veio exagerada).").Value;
        Cfg.Semana = Config.Bind("Semana", "MontarSemana", true, "No APLICAR, monta a semana de treino da equipa principal (evolução + área tática mais fraca).").Value;
        Cfg.Automatico = Config.Bind("Automatico", "Ligado", true, "Roda sozinho com o jogo: a cada IntervaloDias de jogo lê tudo e APLICA (focos, conversas, semana) sem perguntar. Relatório em auto-log.txt.").Value;
        Cfg.IntervaloDias = Config.Bind("Automatico", "IntervaloDias", 7, "Dias de jogo entre ciclos automáticos.").Value;
        Cfg.DiasMinimosFoco = Config.Bind("Tempo", "DiasMinimosFoco", 14, "v1.7.0: um foco individual novo fica pelo menos isto (dias de jogo) antes de poder ser trocado por outro 'melhor'. Afinado sozinho pelo Experimentador (14–42).").Value;
        Cfg.DiasMinimosIntensidade = Config.Bind("Tempo", "DiasMinimosIntensidade", 7, "v1.7.0: depois de mudar a intensidade de um jogador, não a SOBE outra vez antes disto (descer por fisio/cansaço é sempre permitido).").Value;
        Cfg.DiasFisioMemoria = Config.Bind("Tempo", "DiasFisioMemoria", 14, "v1.7.0: se o fisio pediu Meia Intensidade, o jogador não volta a subir antes disto (o fisio deixa de pedir assim que ele desce, e voltava o vai-e-vem).").Value;
        Cfg.DiasEntreConversas = Config.Bind("Tempo", "DiasEntreConversas", 7, "v1.7.0: dias mínimos entre duas conversas de treino com o mesmo jogador.").Value;
        Memoria.DiasParaAvaliar = Config.Bind("Automatico", "DiasParaAvaliarFoco", 42, "Se um foco dura isto (dias de jogo) sem subir os atributos que treina, troca para o próximo melhor.").Value;
        Memoria.DiasBloqueio = Config.Bind("Automatico", "DiasBloqueioFoco", 56, "Dias em que um foco que não rendeu fica fora de escolha para esse jogador.").Value;
        Cfg.Promover = Config.Bind("Evolucao", "TreinarComAEquipaPrincipal", true, "Manda os melhores do Sub-20 (nota alta) treinar com os mais velhos — no máximo 2 por ciclo.").Value;
        Cfg.Mentoria = Config.Bind("Evolucao", "GruposDeMentoria", true, "Cria/renova grupos de mentoria \"Vaz ...\" na equipa principal (veteranos determinados + jovens de potencial). Os teus grupos ficam intactos.").Value;
        TreinoVaz.Mentoria.DiasEntreMudancas = Config.Bind("Evolucao", "DiasEntreMudancasMentoria", 56, "Dias de jogo mínimos entre renovações dos grupos de mentoria.").Value;
        Cfg.Afinar = Config.Bind("Evolucao", "AprenderSozinho", true, "A cada ciclo compara com o anterior e afina os limites (elogio, crítica, dupla, promoção, pesos de foco). Guarda em afinacao.txt.").Value;
        Cfg.ElogiarAPartir = Config.Bind("Conversas", "ElogiarNotaAPartirDe", 7.5, "Nota de treino a partir da qual elogia.").Value;
        Cfg.CriticarAte = Config.Bind("Conversas", "CriticarNotaAte", 6.5, "Nota de treino até a qual critica.").Value;
        Cfg.SubidasParaElogio = Config.Bind("Conversas", "AtributosSubindoParaElogio", 3, "Atributos subindo no relatório para elogiar a evolução.").Value;
        Cfg.QuedasParaCritica = Config.Bind("Conversas", "AtributosCaindoParaCritica", 3, "Atributos caindo no relatório para criticar a evolução.").Value;
        afinaveis = Cfg.Afinaveis;
        ClassInjector.RegisterTypeInIl2Cpp<Painel>();
        Aprendiz.Ligar();
        AddComponent<Painel>();
        Log.LogInfo("[Treino] Treino Vaz carregado. Botão no canto inferior esquerdo (ou F8).");
    }
}

public class Painel : MonoBehaviour
{
    public Painel(IntPtr p) : base(p) { }

    bool aberto, ocupado, simulou;
    string status = "Pronto.";
    readonly List<string> relatorio = new();

    List<Equipe> equipes;

    float proximaChecagem, proximoPulso;
    bool erroUpdate;

    void Update()
    {
        try
        {
            Dados.Tick();
            float t = Time.unscaledTime;
            AnteciparOnze(t);
            if (t >= proximoPulso) { proximoPulso = t + 60f; Plugin.Log.LogInfo($"[Treino] pulso: aberto={aberto} ocupado={ocupado} status={status}"); }
            // Comando por arquivo: BepInEx\TreinoVaz\comando.txt com "simular", "aplicar" ou "diagnostico".
            if (t >= proximaChecagem)
            {
                proximaChecagem = t + 1f;
                string arq = Path.Combine(Plugin.Pasta, "comando.txt");
                if (File.Exists(arq))
                {
                    string cmd = File.ReadAllText(arq).Trim().ToLowerInvariant();
                    File.Delete(arq);
                    Plugin.Log.LogInfo("[Treino] comando por arquivo: " + cmd);
                    if (ocupado) Plugin.Log.LogInfo("[Treino] ocupado, comando ignorado");
                    else if (cmd.StartsWith("aplic")) { if (simulou) Rodar(aplicar: true); else Plugin.Log.LogInfo("[Treino] aplicar recusado: rode simular antes"); }
                    else if (cmd.StartsWith("simul")) Rodar(aplicar: false);
                    else if (cmd.StartsWith("diag")) Diagnostico();
                    else if (cmd.StartsWith("contrat")) Contratar();
                    else if (cmd.StartsWith("painel")) { if (aberto) aberto = false; else Abrir(); }
                    else if (cmd.StartsWith("ficha"))   // "ficha 3" = abre a 3ª sugestão da lista
                    {
                        Contratacoes.LerTopo();
                        if (int.TryParse(cmd.Substring(5).Trim(), out int nf) && nf >= 1 && nf <= Contratacoes.Topo.Count) AbrirFicha(Contratacoes.Topo[nf - 1]);
                    }
                    else if (cmd.StartsWith("propostas")) Propostas.Tratar(true, x => Plugin.Log.LogInfo("[Treino] propostas, só ver: " + x));
            else if (cmd.StartsWith("vendas")) Vendas.Executar(Vendas.LerOrdens(), !cmd.Contains("fazer"), x => Plugin.Log.LogInfo("[Treino] vendas: fim. " + x));
            else if (cmd.StartsWith("explorar")) Vivo.Explorar(x => Plugin.Log.LogInfo("[Treino] " + x));
            else if (cmd.StartsWith("partida trocar")) Substituicoes.Repetir(Avisar, x => Plugin.Log.LogInfo("[Treino] " + x));
            else if (cmd.StartsWith("partida")) Substituicoes.Mostrar(Avisar, x => Plugin.Log.LogInfo("[Treino] " + x));
            else if (cmd.StartsWith("sonda")) Vivo.Sonda(x => Plugin.Log.LogInfo("[Treino] " + x));
                    else if (cmd.StartsWith("compras")) VerCompras();        // só lê as folhas, não envia nada
                    else if (cmd.StartsWith("inscri")) Semana.LerHoje(d => { if (d.HasValue) Inscricao.Ver(d.Value, true, (s, leu) => Plugin.Log.LogInfo("[Treino] inscrições: " + (leu ? s : "o jogo não respondeu"))); });
                    else if (cmd.StartsWith("diretor")) RodarDiretor();
                    else if (cmd.StartsWith("evolucao")) { aberto = true; VerEvolucao(); }
                    else if (cmd.StartsWith("escal")) Escalar();
                    else if (cmd.StartsWith("ponze")) PorOnze();        // põe o último onze calculado, sem reler o save
                    else if (cmd.StartsWith("adversario")) InstruirAdversario(cmd.Contains("ler"));
                    else if (cmd.StartsWith("desfazer")) DesfazerOnze();
                    else if (cmd.StartsWith("espiar tatica")) EspiaoTatica.Ligar();
                    else if (cmd.StartsWith("espiar")) EspiaoDiretor.Ligar();
                    else if (cmd.StartsWith("catalogo"))
                    {
                        ocupado = true; status = "Catálogo de funções...";
                        ComEquipes(l => { var eq = l.FirstOrDefault(x => x.Principal) ?? l.FirstOrDefault(); if (eq == null) { Fim("sem equipa"); return; }
                            Funcoes.Equipa = eq.Ref; string q = Dados.NovoEscopo(); Dados.Segurar(q + ".team", eq.Ref);
                            Dados.LerTodos(new[] { q + ".team.AssistantManagerOrBestCoach" }, jj => { Funcoes.Juiz = Dados.Pegar(jj, q + ".team.AssistantManagerOrBestCoach");
                                Leitor.Jogadores(eq, js => { Funcoes.Humano = Leitor.Humano; Evolucao.Construir(js, Fim); }); }); });
                    }
                    else if (cmd.StartsWith("funcoes"))
                    {
                        ocupado = true; status = "Diagnóstico de funções...";
                        ComEquipes(l => { var eq = l.FirstOrDefault(x => x.Principal) ?? l.FirstOrDefault(); if (eq == null) { Fim("sem equipa"); return; } Funcoes.Diagnosticar(eq, 6, Fim); });
                    }
                }
            }
        }
        catch (Exception e)
        {
            if (!erroUpdate) { erroUpdate = true; Plugin.Log.LogError("[Treino] update: " + e); }
        }
        try { Entrada.Atualizar(); if (Entrada.F8) { if (aberto) aberto = false; else Abrir(); Plugin.Log.LogInfo($"[Treino] F8: aberto={aberto}"); } }
        catch (Exception e) { if (!erroEntrada) { erroEntrada = true; Plugin.Log.LogError("[Treino] teclado/rato: " + e); } }
        try { Entrada.Escudo(aberto ? rectPainel : PrendeContinuar ? new Rect(Screen.width * .8f, 0, Screen.width * .2f, Screen.height * .06f) : RectLancador.Contains(Entrada.Rato) ? RectLancador : new Rect(0, 0, 0, 0)); }
        catch (Exception e) { if (!erroEscudo) { erroEscudo = true; Plugin.Log.LogError("[Treino] escudo: " + e); } }
        try { Substituicoes.Ver(Partida.EmJogo, Avisar); } catch (Exception e) { if (!erroPartida) { erroPartida = true; Plugin.Log.LogWarning("[Treino] partida: " + e); } }
        try { VerPropostas(); } catch (Exception e) { proximaProposta = Time.unscaledTime + 120f; Plugin.Log.LogWarning("[Treino] propostas: " + e.Message); }
        try { Automatico(); } catch (Exception e) { Plugin.Log.LogWarning("[Treino] automático: " + e.Message); }
    }

    bool erroEntrada, erroEscudo, erroPartida;
    int parado, semEstado; float presoDesde;
    /// v1.33.0: enquanto o ciclo corre, o botão Continuar não recebe cliques: avançar o dia a meio deixava conversas e treinos por fazer. No máximo 3 minutos.
    bool PrendeContinuar
    {
        get
        {
            // v1.35.0: também enquanto calcula o onze do dia: quem avançava depressa entrava na partida com a equipa antiga (25/01/2026)
            if (!emCiclo && !ocupado && !(onzeAPor && Escalacao.ACalcular && !Partida.EmJogo())) { presoDesde = 0; return false; }
            if (presoDesde == 0) presoDesde = Time.unscaledTime;
            return Time.unscaledTime - presoDesde < 180f;
        }
    }
    Rect rectPainel;

    // ---------------- aviso no ecrã (por cima de tudo, mesmo com o painel fechado) ----------------
    const float SegundosAviso = 5f;
    float inicioEm, fimAvisoAte;
    bool trabalhando;            // execução que mexe no jogo (aplicar + verificação)
    float pct; string fase = "";
    int equipaAtual, equipasTotal = 1, conversasFeitas, conversasTotal;
    string resumoFinal = "", tituloAviso = "", textoAviso = ""; float avisoAte;
    void Avisar(string titulo, string texto, float segundos) { tituloAviso = titulo; textoAviso = texto ?? ""; avisoAte = Time.unscaledTime + segundos; }

    float ultimoProgresso; int ultimoN = -1;
    void Progresso(string f, float p) { fase = f; pct = Math.Clamp(p, pct, 100f); ultimoProgresso = Time.unscaledTime; }

    void DesenharAviso()
    {
        float t = Time.unscaledTime;
        string titulo, linha2; float barra;
        if (inicioEm > 0) { int s = (int)Math.Ceiling(inicioEm - t); titulo = $"TREINO VAZ começa em {Math.Max(0, s)}s — larga o rato e NÃO cliques no jogo"; linha2 = "Vou ler os jogadores, ajustar o treino, falar com eles e gravar a semana."; barra = -1; }
        else if (trabalhando)
        {
            if (Leitor.ProgN != ultimoN) { ultimoN = Leitor.ProgN; ultimoProgresso = t; }
            if (t - ultimoProgresso > 180f)
            { trabalhando = false; fimAvisoAte = t + 20f; resumoFinal = "parou a meio (3 min sem avançar) — já podes jogar; diz ao Claude para ver o log."; return; }
            if (Leitor.ProgT > 0 && fase.StartsWith("A ler")) pct = Math.Max(pct, BaseLeitura + LarguraLeitura * (equipaAtual + Leitor.ProgN / (float)Leitor.ProgT) / Math.Max(1, equipasTotal));
            titulo = $"TREINO VAZ a trabalhar — {pct:0}%  —  NÃO cliques no jogo";
            linha2 = fase; barra = pct;
        }
        else if (t < fimAvisoAte) { titulo = "TREINO VAZ terminou — podes jogar à vontade"; linha2 = resumoFinal; barra = 100; }
        else if (t < avisoAte && !aberto) { titulo = tituloAviso; linha2 = textoAviso; barra = -1; }
        else return;

        float w = Math.Min(760, Screen.width - 40), linhasTexto = barra >= 0 ? 1 : Math.Clamp(1 + (linha2 ?? "").Count(c => c == '\n'), 1, 5), h = barra >= 0 ? 92 : 46 + 24 * linhasTexto, x = (Screen.width - w) / 2, y = 12;
        GUI.Box(new Rect(x, y, w, h), ""); GUI.Box(new Rect(x, y, w, h), ""); GUI.Box(new Rect(x, y, w, h), "");
        GUI.Label(new Rect(x + 14, y + 8, w - 28, 24), titulo);
        GUI.Label(new Rect(x + 14, y + 32, w - 28, 24 * linhasTexto), linha2);
        if (barra >= 0)
        {
            int n = 50, cheios = (int)Math.Round(barra / 100f * n);
            GUI.Label(new Rect(x + 14, y + 58, w - 28, 24), "[" + new string('█', cheios) + new string('·', n - cheios) + $"]  {barra:0}%");
        }
    }

    float BaseLeitura => verificando ? 85f : 3f;
    float LarguraLeitura => verificando ? 14f : 57f;

    // ---------------- modo automático ----------------
    float proximaData;
    bool lendoData, cicloAuto, verificando, semanaGuardada, emCiclo;
    // v1.7.0: se só a semana falhou (dia de jogo / calendário), no dia seguinte repito SÓ a semana — nunca mais o ciclo inteiro
    bool soSemana, semanaPendente, jogadoresOk = true;
    float ocupadoDesde; string statusVisto = "";

    /// Se uma execução ficar 5 minutos sem mudar de estado, destrava (uma leitura do jogo que nunca respondeu).
    void Vigia()
    {
        float t = Time.unscaledTime;
        if (!ocupado && !emCiclo) { ocupadoDesde = t; return; }
        string marca = status + "|" + Leitor.ProgN + "|" + conversasFeitas + "|" + inicioEm;
        if (marca != statusVisto) { statusVisto = marca; ocupadoDesde = t; return; }
        if (t - ocupadoDesde < 300f) return;
        Plugin.Log.LogWarning($"[Treino] vigia: 5 min parado em \"{status}\" — destravado; o ciclo será repetido no próximo dia de jogo.");
        Falhas.Tentar("gravar auto-log.txt", () => File.AppendAllLines(Path.Combine(Plugin.Pasta, "auto-log.txt"), new[] { $"===== {DateTime.Now:yyyy-MM-dd HH:mm} VIGIA: execução parada 5 min em \"{status}\" — destravada" }));
        ocupado = false; emCiclo = false; verificando = false; cicloAuto = false; trabalhando = false; inicioEm = 0;
        fimAvisoAte = t + 15f; resumoFinal = "o Treino Vaz parou a meio e destravou-se — podes jogar; repete no próximo dia.";
        ocupadoDesde = t;
    }
    List<string> relatorioGuardado = new();
    int ultimaDataVista, ultimoCiclo;
    string ArqAuto => Carreira.Arq("auto-estado.txt");
    int semCarreira;
    // v1.25.1: intensidades que o fisio recusou na releitura e foram logo baixadas (id → intensidade final)
    readonly Dictionary<long, string> corrigidos = new(); readonly Dictionary<long, int> vezesCorrigido = new(); int corrigidosAgora;

    void OuvirFisio(Jogador j, Plano p)
    {
        if (!p.Intensidade.HasValue || j.PessoaId == 0) return;
        int atual = j.Intensidades.FindIndex(x => Regras.Igual(x.Nome, j.IntensidadeAtual)), alvo = j.Intensidades.FindIndex(x => Regras.Igual(x.Nome, p.Intensidade.Value.Nome));
        vezesCorrigido.TryGetValue(j.PessoaId, out int vezes);
        if (atual < 0 || !Fisio.Corrige(Auditor.Esperava(j.Nome, j.Intensidades[atual].Nome), atual, alvo, j.RecomendacaoIntensidade, vezes)) return;
        if (Escritor.Aplicar(new Plano { J = j, Intensidade = p.Intensidade, MotivoIntensidade = p.MotivoIntensidade }) == 0) return;
        vezesCorrigido[j.PessoaId] = vezes + 1; corrigidos[j.PessoaId] = p.Intensidade.Value.Nome; corrigidosAgora++;
        MemoriaDias.Marcar(j, "intens");
        Auditor.Substituir(j.Nome, j.Intensidades[atual].Nome, p.Intensidade.Value.Nome);
        relatorioGuardado.Add($"  {j.Nome}: {j.IntensidadeAtual} → {p.Intensidade.Value.Nome} logo a seguir ({p.MotivoIntensidade})");
        Auditor.Alertas.Add($"[INFO] {j.Nome}: o fisio não aceitou {j.IntensidadeAtual}; ficou em {p.Intensidade.Value.Nome} no mesmo dia");
    }

    void Automatico()
    {
        Vigia();
        if (Falhas.PorAvisar() is string mau) AvisarDepois("TREINO VAZ: não consegui ler ou gravar dados", mau + ". O pormenor está no painel e na auditoria.", 15f);
        if (ocupado || emCiclo || lendoData) return;
        float t = Time.unscaledTime;
        if (t < proximaData) return;
        proximaData = t + 5f;
        lendoData = true;
        Semana.LerCarreira((d, chave) =>
        {
            lendoData = false;
            if (!d.HasValue || ocupado || emCiclo || d.Value.Year < 2000) return;   // menu/carregamento devolve 01/01/1900
            int hoje = d.Value.DayNumber;
            // v1.25.0: primeiro saber de que carreira é a memória; sem isso não se treina
            if (Carreira.Ver(chave, hoje, out bool pronta))
            {
                Plugin.CarregarCarreira(hoje);
                try
                {
                    if (Carreira.TrocarPainel(Plugin.Pasta, Carreira.Chave))
                    {
                        Escalacao.Esquecer(); Contratacoes.Esquecer(); Diretor.Esquecer(); diaEscalado = "";
                        Escalacao.Ler(); Contratacoes.LerTopo(); Diretor.Ler();
                        Plugin.Log.LogInfo("[Treino] painel trocado para a carreira " + Carreira.Chave);
                    }
                }
                catch (Exception e) { Plugin.Log.LogWarning("[Treino] painel da carreira: " + e.Message); }
                ultimoCiclo = 0; semanaPendente = false; ultimaDataVista = 0; simulou = false;
                Falhas.LerMemoria("data do último ciclo", ArqAuto, l => { var c = string.Concat(l).Trim().Split(';'); int.TryParse(c[0], out ultimoCiclo); semanaPendente = c.Length > 1 && c[1] == "1"; });
            }
            if (pronta) { Memoria.Hoje = hoje; semCarreira = 0; }
            else if (chave != null) proximaData = Time.unscaledTime + 1f;      // falta só a segunda leitura
            else if (++semCarreira == 24) { Plugin.Log.LogWarning("[Treino] não consegui identificar a carreira (clube e treinador): treino parado"); Avisar("TREINO VAZ: não sei que carreira é esta", "O treino automático fica parado até o jogo dizer o clube e o treinador.", 15f); }
            VerInscricoes(d.Value);
            if (!Plugin.Cfg.Automatico) return;
            // v1.35.4: uma vez por dia pergunto ao jogo quando é o próximo jogo (o save pode não o ter)
            if (diaProximo != hoje && Plugin.EscalarSozinho)
            {
                diaProximo = hoje; Escalacao.JogoAoVivo = "";
                Vivo.Proximo((dj, _) => { if (dj.HasValue) Escalacao.JogoAoVivo = dj.Value.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture); else if (++semProximo % 5 != 0) diaProximo = 0; });
                proximaData = Time.unscaledTime + 1f; return;
            }
            if (OnzeDoDia(hoje)) return;                   // primeiro o onze; o ciclo de treino vem a seguir
            if (!pronta) return;
            if (hoje == ultimaDataVista) return;          // só age quando o dia do jogo muda (ou no arranque)
            bool primeiraVez = ultimaDataVista == 0;
            // v1.33.0: com o jogo a passar os dias, a leitura vinha a meio (17 de 29 titulares em 12/01/2026) e o ciclo repetia-se dias depois. Espero que ele pare.
            if (Partida.Impede() is string espera && (espera.Contains("processar") || espera.Contains("partida") || ++semEstado < 20)) { parado = 0; proximaData = Time.unscaledTime + 1f; return; }
            if (++parado < 3) { proximaData = Time.unscaledTime + 1f; return; }      // três leituras seguidas parado: não é só uma pausa entre dois dias
            parado = semEstado = 0;
            ultimaDataVista = hoje;
            bool vence = CicloRegra.Vence(ultimoCiclo, hoje, Plugin.Cfg.IntervaloDias);
            bool soSem = !vence && semanaPendente && Plugin.Cfg.Semana;
            if (!vence && !soSem) { status = $"Automático: próximo ciclo em {CicloRegra.Faltam(ultimoCiclo, hoje, Plugin.Cfg.IntervaloDias)} dia(s) de jogo."; return; }
            // no arranque espera um pouco para o save assentar
            Dados.Depois(primeiraVez ? 10f : 0f, () =>
            {
                if (ocupado || emCiclo) return;
                emCiclo = true;                                   // do aviso até ao fim da verificação nada mais arranca
                // v1.9.0: sem jogadores (sem clube, equipa a carregar) o ciclo corria inteiro todos os dias para nada
                Leitor.TemJogadores(tem =>
                {
                if (!tem) { emCiclo = false; ultimaDataVista = 0; proximaData = Time.unscaledTime + 120f; status = "Automático: sem jogadores para treinar ou o jogo está ocupado — volto a ver daqui a 2 minutos."; return; }
                inicioEm = Time.unscaledTime + SegundosAviso;
                Plugin.Log.LogInfo($"[Treino] aviso: ciclo automático começa em {SegundosAviso}s");
                Dados.Depois(SegundosAviso, () =>
                {
                    inicioEm = 0;
                    if (ocupado) { emCiclo = false; return; }
                    if (Partida.Impede() is string andou && (andou.Contains("processar") || andou.Contains("partida"))) { emCiclo = false; ultimaDataVista = 0; return; }      // o jogo avançou durante o aviso
                    Plugin.Log.LogInfo($"[Treino] ciclo automático ({d.Value:dd/MM/yyyy})");
                    cicloAuto = true; soSemana = soSem; jogadoresOk = true;
                    Memoria.Hoje = hoje;
                    Rodar(aplicar: true);
                });
                });
            });
        });
    }

    // ---------------- v1.30.0: jogadores por inscrever ----------------
    int diaInscricao, tentativasInscricao; bool lendoInscricao; float proximaInscricao;
    /// Uma leitura por dia de jogo, fora das partidas. Não faz esperar o onze nem o treino.
    void VerInscricoes(DateOnly hoje)
    {
        if (hoje.DayNumber == diaInscricao || lendoInscricao || Time.unscaledTime < proximaInscricao || Partida.Impede() != null) return;
        lendoInscricao = true; proximaInscricao = Time.unscaledTime + 10f;
        Dados.Depois(30f, () => lendoInscricao = false);      // se a leitura se perder, volto a tentar
        Inscricao.Ver(hoje, false, (s, leu) =>
        {
            lendoInscricao = false;
            if (!leu && ++tentativasInscricao < 5) return;
            tentativasInscricao = 0; diaInscricao = hoje.DayNumber;
            if (!leu) { Plugin.Log.LogInfo("[Treino] inscrições: o jogo não respondeu hoje"); return; }
            if (s.Length == 0) return;
            Plugin.Log.LogInfo("[Treino] inscrições, aviso: " + s); AvisarDepois("TREINO VAZ: jogador por inscrever", s, 20f);
        });
    }
    /// Espera que o aviso que está no ecrã acabe, para não o tapar.
    void AvisarDepois(string titulo, string texto, float segundos, int vez = 0)
    {
        if (Time.unscaledTime < avisoAte && vez < 60) Dados.Depois(1f, () => AvisarDepois(titulo, texto, segundos, vez + 1)); else Avisar(titulo, texto, segundos);
    }

    // ---------------- v1.19.0: onze no dia da partida, sem gravar ----------------
    int diaProximo, semProximo, diaTentado, diaEspera; float esperaOnzeAte, esperaDiaAte;
    /// true = estou a escalar para a partida de hoje; o ciclo de treino espera (no máximo 2 minutos).
    bool OnzeDoDia(int hoje)
    {
        if (!Plugin.EscalarSozinho) return false;
        if (Time.unscaledTime < esperaOnzeAte) return Escalacao.ACalcular || onzeAPor;
        string dia = DateOnly.FromDayNumber(hoje).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        if (diaTentado == hoje || diaEscalado == dia) return false;
        bool? ha = Escalacao.HaJogo(dia);
        if (ha == false) return false;
        if (ha == null)      // v1.35.6: não se sabe se há jogo. O treino espera um minuto em vez de passar à frente do onze
        {
            if (diaEspera != hoje) { diaEspera = hoje; esperaDiaAte = Time.unscaledTime + 60f; }
            return Time.unscaledTime < esperaDiaAte;
        }
        // v1.24.0: em dia de jogo o treino espera pelo onze. Antes, com o jogo a processar, o treino passava à frente e o onze só vinha com a partida já aberta (21/11/2027).
        if ((Partida.Impede() ?? (Escalacao.ACalcular || Contratacoes.ARodar ? "a ler o save" : null)) is string porque)
        {
            // v1.28.1: com a partida aberta o dia fica fechado. Antes, ao acabar o jogo, escalava outra vez e punha reservas por cansaço (15/01/2028)
            if (porque.Contains("partida")) { diaTentado = hoje; Plugin.Log.LogInfo($"[Treino] dia de jogo ({dia}): a partida já está aberta, hoje não escalo sozinho"); return false; }
            if (diaEspera != hoje) { diaEspera = hoje; esperaDiaAte = Time.unscaledTime + 60f; }
            proximaData = Time.unscaledTime + 0.5f;
            return Time.unscaledTime < esperaDiaAte;
        }
        diaTentado = hoje; esperaOnzeAte = Time.unscaledTime + 120f; onzeAPor = true;
        Plugin.Log.LogInfo($"[Treino] dia de jogo ({dia}): a escalar com os dados ao vivo");
        Avisar("TREINO VAZ: hoje há jogo, a preparar a equipa", "Uns segundos e está pronta.", 12f);
        CalcularOnze(false);
        return true;
    }
    bool onzeAPor;

    void FimDoCicloAuto(bool semanaFeita)
    {
        cicloAuto = false;
        Memoria.Salvar(); MemoriaDias.Salvar();
        Falhas.Tentar("gravar auto-log.txt", () =>
        {
            var cab = $"===== Ciclo automático{(soSemana ? " (SÓ A SEMANA: jogadores já tratados em " + DateOnly.FromDayNumber(ultimoCiclo).ToString("dd/MM") + ")" : "")} {DateTime.Now:yyyy-MM-dd HH:mm} — dia do jogo {DateOnly.FromDayNumber(ultimaDataVista):dd/MM/yyyy}";
            File.AppendAllLines(Path.Combine(Plugin.Pasta, "auto-log.txt"), new[] { cab }.Concat(relatorio).Append(""), new UTF8Encoding(false));
        });
        // jogadores (foco, intensidade, conversas) contam como feitos mesmo que a semana falhe: amanhã só a semana é repetida
        if (!soSemana && jogadoresOk) ultimoCiclo = ultimaDataVista;
        semanaPendente = !semanaFeita;
        Falhas.Tentar("gravar a data do último ciclo", () => File.WriteAllText(ArqAuto, ultimoCiclo + ";" + (semanaPendente ? "1" : "0")), true);      // sem ela o ciclo repete-se ao reabrir o jogo
        if (!semanaFeita) status += " (semana ficou para o próximo dia: hoje há jogo ou o calendário não abriu — amanhã repito SÓ a semana)";
        soSemana = false;
    }

    int topo; // primeira linha do relatório visível
    bool erroGui;

    // Só GUI.* com retângulos fixos: o FM27 removeu o GUILayout da compilação.
    void OnGUI()
    {
        Falhas.Tentar("desenhar o aviso", DesenharAviso);
        try { Desenhar(); if (Event.current != null && Event.current.type == EventType.Repaint) Entrada.FimDoQuadro(); }
        catch (Exception e)
        {
            if (!erroGui) { erroGui = true; Plugin.Log.LogError("[Treino] painel: " + e); }
        }
    }

    // o jogo em janela sem moldura fica por trás da barra de tarefas do Windows (48 px): nada do painel pode lá ficar
    const float Margem = 64f;
    static Rect RectLancador => new Rect(8, Screen.height - Margem - 32, 130, 30);

    void Desenhar()
    {
        if (!aberto)
        {
            if (Entrada.Botao(RectLancador, "Treino Vaz")) Abrir();
            return;
        }
        float w = Math.Min(1140, Screen.width - 16), h = Math.Min(620, Screen.height - 80 - Margem);
        float x = 8, y = Screen.height - h - Margem;
        rectPainel = new Rect(x, y, w, h);
        for (int i = 0; i < 9; i++) GUI.Box(new Rect(x, y, w, h), "");   // cada caixa é meio transparente: várias dão fundo legível
        float cx = x + 12, cy = y + 10, cw = w - 24;
        GUI.Label(new Rect(cx, cy, cw - 50, 24), Plugin.Cfg.Automatico ? "TREINO VAZ  -  AUTOMATICO LIGADO" : "TREINO VAZ  -  manual");
        GUI.Label(new Rect(cx + 330, cy, cw - 380, 24), Falhas.Resumo());
        var rectX = new Rect(x + w - 40, y + 6, 32, 26);
        if (Entrada.Botao(rectX, "X")) aberto = false;
        cy += 24;
        GUI.Label(new Rect(cx, cy, cw, 40), status); cy += 40;
        GUI.enabled = !ocupado;
        bool antes = GUI.enabled;
        GUI.enabled = antes && simulou;
        if (Entrada.Botao(new Rect(cx, cy, cw - 110, 36), simulou ? "APLICAR TREINO (o que a simulacao mostrou)" : "APLICAR (rode Simular antes)")) Rodar(aplicar: true);
        GUI.enabled = antes;
        if (Entrada.Botao(new Rect(cx + cw - 100, cy, 100, 36), "Simular")) Rodar(aplicar: false);
        cy += 42;
        if (Entrada.Botao(new Rect(cx, cy, 240, 28), "Diagnostico (para o Claude)")) Diagnostico();
        GUI.enabled = !Contratacoes.ARodar;
        if (Entrada.Botao(new Rect(cx + 400, cy, 150, 28), Contratacoes.ARodar ? "A ler o save..." : "Atualizar sugestoes")) Contratar();
        GUI.enabled = true;
        if (Entrada.Botao(new Rect(cx + 560, cy, 130, 28), verTopo && !verOnze ? "Ver relatorio" : "Ver contratacoes")) { verTopo = verOnze || !verTopo; verOnze = false; if (verTopo) Contratacoes.LerTopo(); }
        GUI.enabled = !ocupado && (!Contratacoes.ARodar || Escalacao.ACalcular);
        if (Entrada.Botao(new Rect(cx + 700, cy, 150, 28), "ESCALAR ONZE")) Escalar();
        GUI.enabled = true;
        if (Entrada.Botao(new Rect(cx + 860, cy, 120, 28), "EVOLUCAO")) VerEvolucao();
        if (Entrada.Botao(new Rect(cx + 250, cy, 140, 28), "Abrir pasta")) Application.OpenURL("file:///" + Plugin.Pasta.Replace('\\', '/'));
        GUI.enabled = true;
        var rectFechar = new Rect(cx + cw - 90, cy, 90, 28);
        if (Entrada.Botao(rectFechar, "Fechar")) aberto = false;
        cy += 36;
        if (verOnze) { DesenharOnze(cx, cy, cw, y + h - cy - 8); return; }
        if (verTopo) { DesenharTopo(cx, cy, cw, y + h - cy - 8); return; }
        // relatório com setas em vez de barra de rolagem
        float alturaLinha = 20;
        int cabem = Math.Max(1, (int)((y + h - cy - 40) / alturaLinha));
        topo = Math.Clamp(topo, 0, Math.Max(0, relatorio.Count - cabem));
        for (int i = 0; i < cabem && topo + i < relatorio.Count; i++)
            GUI.Label(new Rect(cx, cy + i * alturaLinha, cw, alturaLinha), relatorio[topo + i]);
        float by = y + h - 34;
        if (Entrada.Botao(new Rect(cx, by, 60, 26), "^")) topo -= cabem;
        if (Entrada.Botao(new Rect(cx + 66, by, 60, 26), "v")) topo += cabem;
        GUI.Label(new Rect(cx + 136, by + 4, 300, 22), relatorio.Count == 0 ? "" : $"linhas {topo + 1}-{Math.Min(relatorio.Count, topo + cabem)} de {relatorio.Count}");
    }

    void ComEquipes(Action<List<Equipe>> entao)
    {
        Leitor.EquipesComNome(l => { equipes = l; Plugin.Log.LogInfo($"[Treino] equipes: {string.Join(", ", l.Select(q => q.Nome + (q.Principal ? "*" : "")))}"); entao(l); });
    }

    // v1.9.0: a verificação só relê quem mudou; tempos de cada fase vão para o relatório
    readonly Dictionary<long, HashSet<long>> mudados = new();
    bool verificarTudo, segundaVerificacao;
    float inicioRodar, inicioCiclo;

    void Rodar(bool aplicar)
    {
        if (!Carreira.Aberta) { cicloAuto = false; emCiclo = false; Fim("Ainda não sei que carreira é esta: espera uns segundos com o save aberto e tenta outra vez."); return; }
        inicioRodar = Time.unscaledTime;
        corrigidosAgora = 0;
        if (!verificando) { corrigidos.Clear(); vezesCorrigido.Clear(); mudados.Clear(); verificarTudo = false; segundaVerificacao = false; inicioCiclo = inicioRodar; }
        Leitor.SemConversas = verificando || soSemana;
        Plugin.Log.LogInfo($"[Treino] Rodar aplicar={aplicar}");
        PlanoEvolucao.Ler(Path.Combine(Plugin.Pasta, "evolucao-prioridade.txt"));
        ocupado = true; relatorio.Clear();
        status = (verificando ? "[verificação] " : cicloAuto ? "[auto] " : "") + "Lendo equipes...";
        if (!verificando) { Auditor.Comecar(); Auditor.Esperado.Clear(); }
        if (aplicar && !verificando) { emCiclo = true; trabalhando = true; pct = 0; conversasFeitas = 0; conversasTotal = 0; Progresso("A ler as equipas...", 1); }
        if (verificando) Progresso("A confirmar no jogo que cada mudança pegou...", 85);
        var pendentes = new List<string>();
        bool semanaOk = true;
        ComEquipes(lista =>
        {
            // v1.25.2: sem o nome verdadeiro não treina: o automático volta a tentar daqui a 2 minutos
            if (!verificando && lista.Count > 0 && Leitor.Incompletas(lista))
            {
                if (cicloAuto) { ultimaDataVista = 0; proximaData = Time.unscaledTime + 120f; }
                cicloAuto = false; trabalhando = false; emCiclo = false;
                Fim("O jogo ainda não deu todas as equipas com o nome: não mexi em nada, tenta daqui a pouco."); return;
            }
            equipasTotal = Math.Max(1, lista.Count);
            if (lista.Count == 0) { verificando = false; cicloAuto = false; trabalhando = false; emCiclo = false; Fim("Nenhuma equipe encontrada (abre um save e vai à tela Treino)."); return; }
            int total = 0, mudancas = 0;
            var conversas = new List<(Jogador, TipoConversa)>();
            var semOferta = new List<string>();
            var fotos = new List<Afinador.Foto>();
            bool mentoriaFeita = false;
            Equipe eqPrincipal = null; List<Jogador> jogsPrincipal = null; bool principalOk = false;
            int promovidos = 0;
            float inicioConversas = 0;
            var lidas = new Dictionary<int, Lida>();
            Proxima(0);

            // v1.31.0: a equipa seguinte lê-se enquanto o calendário desta abre; na verificação (só leitura) lêem-se duas ao mesmo tempo.
            // A leitura antecipada só vale se vier completa: o que faltar é relido com o jogo sossegado, como antes.
            HashSet<long> Quem(int i) => !verificando || verificarTudo ? null : mudados.TryGetValue(lista[i].Id, out var s) ? s : new HashSet<long>();
            Lida Pedir(int i, bool antecipada)
            {
                if (i >= lista.Count) return null;
                if (lidas.TryGetValue(i, out var ja)) return ja;
                var so = Quem(i);
                if (so != null && so.Count == 0) return null;       // nada mudou nesta equipa
                var r = lidas[i] = new Lida { Antecipada = antecipada, Inicio = Time.unscaledTime };
                Tatica.Lugares(lista[i], (lugares, info) => Leitor.Jogadores(lista[i], jogs =>
                {
                    r.Lugares = lugares; r.Info = info; r.Jogs = jogs; r.Pronta = true; r.Demorou = Time.unscaledTime - r.Inicio;
                    var e = r.Espera; r.Espera = null; e?.Invoke();
                }, so, antecipada));
                return r;
            }
            void Quando(Lida r, Action a) { if (r == null || r.Pronta) a(); else r.Espera += a; }
            void Receber(int i, Action<List<Lugar>, string, List<Jogador>> usar)
            {
                float t0 = Time.unscaledTime;
                var r = Pedir(i, false);
                Quando(r, () =>
                {
                    void Usar(string nota) { Plugin.Log.LogInfo($"[Treino] TEMPO: {lista[i].Nome}, leitura {r.Demorou:0.0} s, à espera dela {Time.unscaledTime - t0:0.0} s{nota}."); usar(r.Lugares, r.Info, r.Jogs); }
                    if (!r.Antecipada) { Usar(""); return; }
                    var maus = r.Jogs.Where(j => !Leu(j)).ToList();
                    if (r.Jogs.Count == 0 || r.Jogs.Count < (Quem(i)?.Count ?? 0) || r.Lugares.Count != 11 || maus.Any(j => j.PessoaId == 0))
                    { lidas.Remove(i); r = Pedir(i, false); Quando(r, () => Usar(" (lida outra vez: a antecipada veio incompleta)")); return; }
                    if (maus.Count == 0) { Usar(" (antecipada)"); return; }
                    Leitor.Jogadores(lista[i], outra =>
                    {
                        foreach (var j in outra) { int k = r.Jogs.FindIndex(x => x.PessoaId == j.PessoaId); if (k >= 0) r.Jogs[k] = j; }
                        Usar($" (antecipada, {maus.Count} relidos)");
                    }, maus.Select(j => j.PessoaId).ToHashSet());
                });
            }

            void Proxima(int i)
            {
                if (i >= lista.Count && !aplicar && !verificando && Plugin.Cfg.Mentoria && jogsPrincipal != null && !mentoriaFeita)
                {
                    mentoriaFeita = true;
                    relatorio.Add("== Mentoria (simulação: o que eu montaria; os teus grupos atuais são respeitados no APLICAR)");
                    foreach (var g in TreinoVaz.Mentoria.Planear(jogsPrincipal, new HashSet<long>(), relatorio)) relatorio.Add($"  {g.Nome}: {g.Motivo}");
                }
                if (i >= lista.Count && aplicar && !verificando && !soSemana && Plugin.Cfg.Mentoria && principalOk && jogsPrincipal != null && !mentoriaFeita)
                {
                    mentoriaFeita = true;
                    status = "Grupos de mentoria...";
                    if (trabalhando) Progresso("A montar os grupos de mentoria...", 58);
                    int hojeM = Memoria.Hoje;
                    TreinoVaz.Mentoria.Executar(eqPrincipal, jogsPrincipal, hojeM, relatorio, () => Dados.Depois(0.2f, () => Proxima(i)));
                    return;
                }
                if (i >= lista.Count)
                {
                    relatorio.Add($"== Conversas de treino ({conversas.Count}); sem conversa disponível no jogo: {semOferta.Count}" + (semOferta.Count > 0 ? " (" + string.Join(", ", semOferta) + ")" : ""));
                    if (aplicar && conversas.Count > 0)
                    {
                        status = $"Conversando com {conversas.Count} jogadores...";
                        conversasTotal = conversas.Count; conversasFeitas = 0;
                        Progresso($"A falar com os jogadores (0/{conversasTotal})...", 60);
                        inicioConversas = Time.unscaledTime;
                        relatorio.Add("== Resultado das conversas");
                        Conversa.Rodar(Leitor.Humano, conversas, linha =>
                        {
                            relatorio.Add(linha); Auditor.Conversas(new[] { linha });
                            foreach (var (jc, _) in conversas)
                                if (linha.TrimStart().StartsWith(jc.Nome + ":") && linha.Contains("→ feito")) MemoriaDias.Marcar(jc, "conversa");
                            conversasFeitas++; Progresso($"A falar com os jogadores ({conversasFeitas}/{conversasTotal})...", 60 + 24f * conversasFeitas / Math.Max(1, conversasTotal));
                        }, () => { Plugin.Log.LogInfo($"[Treino] TEMPO: {conversasTotal} conversas {Time.unscaledTime - inicioConversas:0.0} s."); Concluir(); });
                        return;
                    }
                    Concluir();
                    return;
                }
                void Concluir()
                {
                    if (!aplicar) simulou = true;
                    if (aplicar && Plugin.Cfg.Semana) Semana.VoltarAoTreino();
                    if (aplicar) { Memoria.Salvar(); MemoriaDias.Salvar(); Reverter.Concluido(); }
                    if (aplicar && Plugin.Cfg.Afinar && Memoria.Hoje > 0 && fotos.Count > 0)
                    {
                        foreach (var (jj, tt) in conversas) if (tt == TipoConversa.TreinarComMaisVelhos) Afinador.MarcarPromovido(jj.PessoaId);
                        var ap = Afinador.Fechar(fotos, Plugin.Cfg);
                        relatorio.AddRange(ap); foreach (var l in ap) Plugin.Log.LogInfo("[Treino] " + l);
                    }
                    if (verificando)
                    {
                        // o jogo às vezes demora a mostrar a mudança: relê uma vez antes de dizer que não pegou
                        // v1.25.1: baixou alguém a pedido do fisio → relê para confirmar (cada jogador no máximo 2 vezes, por isso acaba)
                        if (corrigidosAgora > 0) { status = "[verificação] a confirmar o que o fisio pediu..."; Dados.Depois(3f, () => Rodar(aplicar: false)); return; }
                        if (!segundaVerificacao && Auditor.Faltam(pendentes) > 0)
                        { segundaVerificacao = true; status = "[verificação] a confirmar outra vez..."; Dados.Depois(3f, () => Rodar(aplicar: false)); return; }
                        verificando = false;
                        Auditor.Verificacao(pendentes);
                        if (corrigidos.Count > 0)
                        {
                            relatorioGuardado.Add($"FISIO: {corrigidos.Count} jogadores baixados no mesmo dia, sem esperar pelo próximo ciclo.");
                            try { MemoriaDias.Salvar(); if (Plugin.Cfg.Afinar) Afinador.CorrigirFotos(Memoria.Hoje, corrigidos); } catch (Exception ex) { Plugin.Log.LogWarning("[Treino] fisio: " + ex.Message); }
                        }
                        relatorioGuardado.Add($"TEMPO: verificação {Time.unscaledTime - inicioRodar:0} s; ciclo inteiro {Time.unscaledTime - inicioCiclo:0} s.");
                        Plugin.Log.LogInfo("[Treino] " + relatorioGuardado[^1]);
                        if (!soSemana) Auditor.Escrever(cicloAuto ? "ciclo automático" : "aplicar", true);   // só-semana não apaga a auditoria dos jogadores
                        relatorio.Clear(); relatorio.AddRange(relatorioGuardado);
                        relatorio.Add(Auditor.NaoPegou.Count == 0 ? $"AUDITORIA: {Auditor.Esperado.Count} mudanças confirmadas no jogo." : $"AUDITORIA: {Auditor.NaoPegou.Count} mudanças NÃO PEGARAM: " + string.Join("; ", Auditor.NaoPegou));
                        if (Auditor.NaoPegou.Count >= 5) relatorio.Insert(relatorio.Count - 1, Auditor.Porque);
                        relatorio.Add($"AUDITORIA: {Auditor.Alertas.Count} alertas — ver auditoria.txt");
                        File.WriteAllLines(Path.Combine(Plugin.Pasta, "ultimo-aplicar.txt"), relatorio, new UTF8Encoding(false));
                        ocupado = false;
                        status = relatorio[relatorio.Count - 2];
                        trabalhando = false; emCiclo = false; pct = 100; fimAvisoAte = Time.unscaledTime + 12f;
                        resumoFinal = (Auditor.NaoPegou.Count == 0 ? $"{Auditor.Esperado.Count} mudanças confirmadas" : $"{Auditor.NaoPegou.Count} mudanças não pegaram") + $", {conversasFeitas} conversas. Lembra-te de salvar. Detalhes: auditoria.txt";
                        if (cicloAuto) FimDoCicloAuto(semanaGuardada);
                        return;
                    }
                    relatorio.Add($"TEMPO: {(aplicar ? "leitura, mudanças, conversas e semana" : "simulação")} {Time.unscaledTime - inicioRodar:0} s ({total} jogadores, {Leitor.Paralelo} ao mesmo tempo).");
                    Plugin.Log.LogInfo("[Treino] " + relatorio[^1]);
                    File.WriteAllLines(Path.Combine(Plugin.Pasta, aplicar ? "ultimo-aplicar.txt" : "ultima-simulacao.txt"), relatorio, new UTF8Encoding(false));
                    Fim(aplicar ? $"{(cicloAuto ? "[auto] " : "")}Feito: {mudancas} mudanças em {total} jogadores. A verificar..." 
                                : $"Simulação: {mudancas} mudanças sugeridas em {total} jogadores (nada foi gravado).");
                    if (!aplicar) { Auditor.Escrever("simulação", false); return; }
                    // releitura do jogo para confirmar que cada mudança pegou
                    relatorioGuardado = new List<string>(relatorio); semanaGuardada = semanaOk || !Plugin.Cfg.Semana;
                    Dados.Depois(2f, () => { verificando = true; Rodar(aplicar: false); });
                }
                var eq = lista[i];
                HashSet<long> so = null;
                if (verificando && !verificarTudo)
                {
                    if (!mudados.TryGetValue(eq.Id, out so)) { Dados.Depois(0f, () => Proxima(i + 1)); return; }   // nada mudou nesta equipa
                }
                status = $"Lendo {eq.Nome}...";
                equipaAtual = i;
                if (trabalhando) Progresso($"A ler {eq.Nome} ({i + 1}/{lista.Count})...", BaseLeitura + LarguraLeitura * i / Math.Max(1, lista.Count));
                if (verificando) { Pedir(i, false); Pedir(i + 1, true); }
                Receber(i, (lugares, infoTatica, jogs) =>
                {
                    PlanoEvolucao.Elenco(jogs.Select(j => j.PessoaId));
                    if (so != null && jogs.Count < so.Count) Auditor.Alertas.Add($"[ATENÇÃO] {eq.Nome}: verificação só achou {jogs.Count} dos {so.Count} jogadores mudados");
                    relatorio.Add($"== {eq.Nome} ({jogs.Count} jogadores) - tática: {lugares.Count} lugares lidos; {infoTatica}");
                    if (!verificando) Auditor.Equipa(eq, jogs.Count, lugares.Count, infoTatica);
                    if (!verificando && infoTatica != null && infoTatica.Contains("ATENÇÃO:")) Auditor.Alertas.Add($"[ATENÇÃO] {eq.Nome}: {infoTatica.Substring(infoTatica.IndexOf("ATENÇÃO:") + 9)}");
                    // trava de qualidade: leitura incompleta (jogo ainda a carregar, ecrã a mudar) → não aplica nada nesta equipa
                    int maus = jogs.Count(x => Defeito(x) != null);
                    bool aplicarEquipa = aplicar && jogs.Count > 0 && maus <= jogs.Count / 10;
                    if (aplicar && !aplicarEquipa)
                    {
                        relatorio.Add($"  LEITURA INCOMPLETA em {eq.Nome}: {maus} de {jogs.Count} jogadores mal lidos — NÃO apliquei nada nesta equipa; repito no próximo dia.");
                        if (!verificando) Auditor.Alertas.Add($"[GRAVE] {eq.Nome}: leitura incompleta ({maus}/{jogs.Count}) — nada aplicado, por segurança");
                        semanaOk = false; jogadoresOk = false;
                    }
                    if (eq.Principal) { eqPrincipal = eq; jogsPrincipal = jogs; principalOk = aplicarEquipa; }
                    var linhasCsv = new List<string>();
                    if (Plugin.Cfg.FuncoesEvolucao && !verificando && !soSemana)
                    {
                        if (!Evolucao.Carregado) relatorio.Add("  funções para evoluir: catálogo ainda não lido (comando \"catalogo\") — não mexi nas funções");
                        else foreach (var l in Evolucao.PlanearAprendizes(jogs, lugares)) relatorio.Add(l);
                    }
                    foreach (var j in soSemana ? new List<Jogador>() : jogs)
                    {
                        // v1.25.0: jogador mal lido não recebe decisões nem entra nas contas; volta a ser lido no próximo ciclo
                        if (!verificando && Defeito(j) is string mal)
                        {
                            relatorio.Add($"  {Vazio(j.Nome)}: LEITURA RECUSADA ({mal}) — não mexi neste jogador");
                            Auditor.Alertas.Add($"[ATENÇÃO] {eq.Nome}: leitura recusada de {Vazio(j.Nome)} (id {j.PessoaId}): {mal}");
                            continue;
                        }
                        total++;
                        var p = Regras.Decidir(j, Plugin.Cfg, lugares);
                        if (verificando) OuvirFisio(j, p);
                        var partes = new List<string>();
                        if (p.Intensidade.HasValue) partes.Add($"intensidade {j.IntensidadeAtual} → {p.Intensidade.Value.Nome} ({p.MotivoIntensidade})");
                        if (p.FuncaoComBola != null) partes.Add($"com bola {Vazio(j.FuncaoTreino)} → {p.FuncaoComBola} ({p.MotivoFuncao})");
                        if (p.FuncaoSemBola != null) partes.Add($"sem bola {Vazio(j.FuncaoSemBola)} → {p.FuncaoSemBola} ({p.MotivoFuncao})");
                        var (tc, motivoConversa) = Conversa.Decidir(j, Plugin.Cfg);
                        if (Plugin.Cfg.Promover && !eq.Principal && PlanoEvolucao.Sobe(j.PessoaId, j.Nota ?? 0, Afinador.PromoverNota, promovidos)
                            && j.ConversasElogio.Count > 0 && !Afinador.JaPromovido(j.PessoaId))
                        { tc = TipoConversa.TreinarComMaisVelhos; motivoConversa = PlanoEvolucao.Pronto(j.PessoaId) ? "já pode ter minutos no principal" : $"nota de treino {j.Nota:0.00} ≥ {Afinador.PromoverNota:0.0}"; promovidos++; }
                        int dConv = MemoriaDias.Desde(j, "conversa");
                        if (tc != TipoConversa.Nenhuma && CicloRegra.ConversaCedo(dConv, Plugin.Cfg.DiasEntreConversas))
                        { motivoConversa = $"conversou há {dConv} dia(s) (mínimo {Plugin.Cfg.DiasEntreConversas}): deixo assentar — queria {Conversa.Nome(tc)}"; tc = TipoConversa.Nenhuma; }
                        if (tc != TipoConversa.Nenhuma && (aplicarEquipa || !aplicar)) conversas.Add((j, tc));
                        if (tc != TipoConversa.Nenhuma) relatorio.Add($"  {j.Nome}: {Conversa.Nome(tc)} ({motivoConversa})");
                        else if (motivoConversa.StartsWith("jogo")) semOferta.Add(j.Nome);
                        if (p.Foco != null) partes.Add($"foco {Vazio(j.FocoAtual)} → {p.Foco.Nome} ({p.MotivoFoco})");
                        if (p.Segurei != null && !verificando) relatorio.Add($"  {j.Nome}: SEGUREI — {p.Segurei}");
                        if (!verificando) Auditor.Jogador(eq, j, p, tc, motivoConversa);
                        if (partes.Count > 0) pendentes.Add(j.Nome + " " + string.Join("; ", partes));
                        int feitos = 0;
                        if (partes.Count > 0)
                        {
                            mudancas += partes.Count;
                            if (aplicarEquipa)
                            {
                                if (j.PessoaId == 0 || eq.Id == 0) verificarTudo = true;
                                if (!mudados.TryGetValue(eq.Id, out var ids)) mudados[eq.Id] = ids = new HashSet<long>();
                                ids.Add(j.PessoaId);
                            }
                            if (aplicarEquipa) feitos = Escritor.Aplicar(p);
                            if (aplicarEquipa && p.Foco != null && feitos >= partes.Count) Memoria.Trocou(j, p.Foco.Nome);
                            if (aplicarEquipa && p.Intensidade.HasValue && feitos > 0) MemoriaDias.Marcar(j, "intens");
                            if (aplicarEquipa && p.PapelNovo != null && feitos > 0) Evolucao.Trocou(j);
                            relatorio.Add($"  {j.Nome} [{j.FuncaoAlvo}]: " + string.Join("; ", partes) + (aplicarEquipa && feitos < partes.Count ? "  [NAO GRAVADO]" : ""));
                        }
                        if (Defeito(j) == null) fotos.Add(new Afinador.Foto
                        {
                            Dia = Memoria.Hoje, Id = j.PessoaId, Nome = j.Nome ?? "", Equipe = eq.Nome ?? "", Principal = eq.Principal, Idade = j.Idade,
                            Soma = j.Atributos.Sum(a => a.Valor), Nota = j.Nota ?? 0, Cond = Regras.Condicao(j),
                            Intens = p.Intensidade?.Nome ?? j.IntensidadeAtual ?? "", Foco = p.Foco?.Nome ?? j.FocoAtual ?? "",
                            Conversa = tc == TipoConversa.Nenhuma ? "" : tc == TipoConversa.TreinarComMaisVelhos ? "PROMOVER" : Conversa.Nome(tc).Split(' ')[0],
                        });
                        linhasCsv.Add(Csv(DateTime.Now.ToString("yyyy-MM-dd HH:mm"), eq.Nome, j.Nome, j.Idade.ToString(), j.Posicao, j.FuncaoAlvo,
                            j.Nota?.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) ?? "", Regras.Condicao(j).ToString(), j.Risco,
                            j.FocoAtual, p.Foco?.Nome ?? j.FocoAtual, j.IntensidadeAtual, p.Intensidade?.Nome ?? j.IntensidadeAtual,
                            string.Join(" ", j.Atributos.Select(a => $"{a.Nome}={a.Valor}"))));
                    }
                    if (!verificando) GravarHistorico(linhasCsv);
                    if (!Plugin.Cfg.Semana || verificando) { Dados.Depois(0.1f, () => Proxima(i + 1)); return; }
                    status = $"Semana de {eq.Nome}...";
                    var conds = jogs.Select(Regras.Condicao).Where(c => c > 0).ToList();
                    Semana.CondicaoMedia = conds.Count > 0 ? (int)Math.Round(conds.Average()) : 100;
                    Necessidade.Elenco = jogs;   // v1.4.0: sessões de bola pela necessidade deste elenco
                    Semana.Ler(eq, semanas =>
                    {
                        foreach (var sp in semanas)
                            try { relatorio.AddRange(Semana.Relatorio(sp)); } catch (Exception ex) { relatorio.Add("  semana: erro " + ex.Message); }
                        if (!verificando && semanas.Count > 0 && semanas[0].Areas.Count > 0 && semanas[0].Fatores.Count == 0)
                            Auditor.Alertas.Add($"[ATENÇÃO] {eq.Nome}: não consegui ler os fatores da página Eficácia táctica (relações, adversário, complexidade)");
                        if (!verificando && semanas.Count > 0) foreach (var f in semanas[0].Fatores.Where(f => f.Geral >= 0 && f.Geral < 60 && f.Tipo != "COMPLEX"))
                            Auditor.Alertas.Add($"[ATENÇÃO] {eq.Nome}: eficácia baixa em \"{f.Nome}\" ({f.Geral})");
                        if (!verificando && semanas.Count > 0) foreach (var f in semanas[0].Fatores.Where(f => f.Tipo == "OUTRO"))
                            Auditor.Alertas.Add($"[INFO] {eq.Nome}: fator da eficácia sem tradução/regra: {f.Caminho} = {f.Geral}");
                        if (!aplicarEquipa || semanas.Count == 0 || semanas[0].Dias == null) { Dados.Depois(0.1f, () => Proxima(i + 1)); return; }
                        if (cicloAuto && lista.Any(q => q.Principal) && semanas[0].Jogos.Contains(semanas[0].Hoje))
                        {
                            relatorio.Add($"  {eq.Nome} joga hoje: a semana fica para o próximo dia (não mexo no ecrã em dia de jogo).");
                            semanaOk = false; Dados.Depois(0.1f, () => Proxima(i + 1)); return;
                        }
                        status = $"Abrindo o calendário de {eq.Nome}...";
                        Progresso($"A gravar a semana de {eq.Nome} (o ecrã vai mudar sozinho)...", pct);
                        float abriu = Time.unscaledTime;
                        var seguinte = Pedir(i + 1, true);
                        // nomear e gravar a semana só com o jogo sossegado: uma lista de agendas mal lida criava uma agenda repetida
                        Semana.Preparar(eq, ok => Quando(seguinte, () =>
                        {
                            Plugin.Log.LogInfo($"[Treino] TEMPO: {eq.Nome}, abrir o calendário {Time.unscaledTime - abriu:0.0} s.");
                            float gravou = Time.unscaledTime;
                            if (!ok) semanaOk = false;
                            if (!ok) { relatorio.Add($"  SEMANA DE {eq.Nome} NÃO GRAVADA: não consegui abrir o calendário dela. Abre a tela Treino e aplica de novo."); Dados.Depois(0.3f, () => Proxima(i + 1)); return; }
                            GravarSemanas(0);
                            void GravarSemanas(int k)
                            {
                                if (k >= semanas.Count) { Plugin.Log.LogInfo($"[Treino] TEMPO: {eq.Nome}, gravar as semanas {Time.unscaledTime - gravou:0.0} s."); Dados.Depois(0.3f, () => Proxima(i + 1)); return; }
                                var sp = semanas[k];
                                Semana.Nomear(sp, () =>
                                {
                                    int n = Semana.Gravar(sp);
                                    relatorio.Add(n > 0 ? $"  Semana {sp.Segunda:dd/MM} gravada: {n} sessões" + (sp.Agenda != null ? $", nome \"{sp.NomeAgenda}\"" : (sp.Segunda > sp.Hoje ? " (nome NÃO aplicado)" : "")) + "."
                                                        : $"  Semana {sp.Segunda:dd/MM} NÃO gravada (o jogo recusou ou não havia dias a mudar).");
                                    if (n > 0) mudancas++;
                                    Dados.Depois(0.5f, () => GravarSemanas(k + 1));
                                });
                            }
                        }));
                    });
                });
            }
        });
    }

    sealed class Lida { public bool Antecipada, Pronta; public float Inicio, Demorou; public List<Lugar> Lugares; public string Info; public List<Jogador> Jogs; public Action Espera; }

    /// v1.31.0: veio tudo o que as decisões usam? Na dúvida diz que não, e o jogador é relido.
    static bool Leu(Jogador j) => Leitura.Completa(j.PessoaId, Defeito(j) == null, j.Condicao, j.Nota, j.Intensidades.Count, j.PodeFoco, j.Focos.Count, j.Familiaridade.Count, j.RelatorioLido,
        Leitor.SemConversas || j.ConversaElogio != null && j.ConversaCritica != null, j.FocoAtual, j.IntensidadeAtual, j.FuncaoTreino, j.FuncaoAlvo, j.Personalidade)
        && j.RiscoNivel.HasValue && (j.RecomendacaoIntensidade.HasValue || j.IntensidadeAtual.StartsWith("Sem trabalho")) && j.Treino != null && j.EstadoFoco != null && j.EstadoPosicao != null && j.Atributos.Any(a => a.Categoria != "");

    bool verTopo, verOnze; string copiado = "";

    /// v1.10.2: o painel abre sempre nas indicações de jogadores; o relatório do treino fica a um clique ("Ver relatorio").
    void Abrir()
    {
        aberto = true; verTopo = true; verOnze = false; copiado = "";
        try { Contratacoes.LerTopo(); } catch (Exception e) { Plugin.Log.LogWarning("[Treino] lista de jogadores: " + e.Message); }
        if (relatorio.Count == 0) { Diretor.Ler(); MostrarDiretor(); }      // "Ver relatorio" mostra a última análise do diretor
        Plugin.Log.LogInfo($"[Treino] painel aberto: {Contratacoes.Topo.Count} jogadores na lista");
    }

    /// v1.10.0: as melhores sugestões, prontas para pedir ao Diretor Desportivo. Clicar no nome abre a
    /// ficha no jogo (v1.11.0); a proposta é sempre feita pelo usuário.
    void DesenharTopo(float x, float y, float w, float h)
    {
        var l = Contratacoes.Topo;
        if (l.Count == 0) { GUI.Label(new Rect(x, y, w, 24), "Ainda sem sugestões: grava o jogo e clica em \"Atualizar sugestoes\"."); return; }
        GUI.Label(new Rect(x, y, w, 22), copiado.Length > 0 ? copiado
                                                            : $"Save de {Contratacoes.TopoData}, verba {Contratacoes.TopoVerba}. Clica no jogador para abrir a ficha dele e pede ao Diretor.");
        GUI.enabled = !Compras.ACorrer && !ocupado;
        if (Entrada.Botao(new Rect(x + w - 190, y - 2, 190, 24), Compras.ACorrer ? "A ler as propostas..." : "VER CUSTO REAL")) VerCompras();
        GUI.enabled = true;
        y += 24; h -= 24;
        float passo = Math.Clamp((h - 44) / l.Count, 20f, 26f);
        string secao = "";
        float fim = y + h;
        foreach (var s in l)
        {
            if (s.Secao != secao)
            {
                secao = s.Secao;
                if (y + 20 > fim) break;
                GUI.Label(new Rect(x, y, w, 20), secao == "JA" ? "PARA JOGAR JÁ" : "PROMESSAS"); y += 20;
            }
            if (y + passo > fim) break;
            if (Entrada.Botao(new Rect(x, y, 316, passo - 2), $"{s.Nome} ({s.Idade}, {s.Clube})")) AbrirFicha(s);
            GUI.Label(new Rect(x + 324, y, 226, 22), $"{s.Posicao} {s.Ca}/{s.Pa}");
            GUI.Label(new Rect(x + 556, y, w - 556, 22), Compras.Vistos.TryGetValue(s.Id, out var custo) ? custo : s.Oferta + (s.Nota.Length > 0 ? " | " + s.Nota : ""));
            y += passo;
        }
    }

    /// v1.12.0: onze à esquerda, banco e indisponíveis à direita. Desde a v1.13.0 o botão também põe o onze na tática; o jogo começa sempre pela mão do usuário.
    void DesenharOnze(float x, float y, float w, float h)
    {
        if (Escalacao.Lista.Count == 0) { GUI.Label(new Rect(x, y, w, 24), Contratacoes.ARodar ? "A ler o save..." : "Ainda sem onze: grava o jogo e clica em ESCALAR ONZE."); return; }
        GUI.Label(new Rect(x, y, w, 22), $"{Escalacao.Jogo}  |  save de {Escalacao.Data}  |  {Escalacao.Jovens} jovens da casa no onze" + (Contratacoes.ARodar ? "  |  A ATUALIZAR..." : ""));
        GUI.enabled = (Escalacao.PodeDesfazer || Adversario.PodeDesfazer) && !ocupado;
        if (Entrada.Botao(new Rect(x + w - 150, y - 2, 150, 24), "DESFAZER ONZE")) DesfazerOnze();
        GUI.enabled = true;
        y += 26; h -= 26;
        if (Escalacao.Frase != "") { GUI.Label(new Rect(x, y, w, 22), Escalacao.Frase); y += 24; h -= 24; }      // v1.29.0: força do adversário e quem entra para crescer
        if (rival != "") { GUI.Label(new Rect(x, y, w, 36), rival); y += 38; h -= 38; }
        float meio = w / 2, ya = y, yb = y, fim = y + h;
        GUI.Label(new Rect(x, ya, meio, 20), "ONZE"); ya += 20;
        string tipo = "";
        foreach (var j in Escalacao.Lista)
        {
            bool esq = j.Tipo == "ONZE";
            float px = esq ? x : x + meio + 6;
            if (!esq && j.Tipo != tipo) { tipo = j.Tipo; GUI.Label(new Rect(px, yb, meio, 20), tipo == "BANCO" ? "BANCO" : "NAO PODEM COMECAR"); yb += 20; }
            float py = esq ? ya : yb, alto = esq ? 32 : 24;
            if (py + alto > fim) continue;
            string nota = j.Nota.Length > 0 ? " | " + j.Nota : "";
            if (esq)
            {
                GUI.Label(new Rect(px, py, 186, 22), j.Lugar);
                GUI.Label(new Rect(px + 190, py, meio - 194, 34), $"{j.Nome} ({j.Idade}) {j.Ca}, {j.Condicao}%{nota}");
                ya += alto;
            }
            else { GUI.Label(new Rect(px, py, meio - 10, 22), $"{j.Nome} ({j.Idade}) {j.Ca}, {j.Condicao}%{nota}"); yb += alto; }
        }
    }

    /// Mostra logo o último onze e atualiza-o com o save mais recente.
    void Escalar()
    {
        try { Escalacao.Ler(); } catch (Exception e) { Plugin.Log.LogWarning("[Treino] onze: " + e.Message); }
        verOnze = true; aberto = true; onzeSozinho = false;
        Semana.LerHoje(d => { if (d.HasValue) diaEscalado = d.Value.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture); });      // v1.28.1: escalado pelo botão, hoje já não mexo sozinho
        if (Escalacao.ACalcular) { porNoFim = true; status = "Onze: a acabar de ler o save, ponho a equipa assim que terminar..."; return; }
        if (Contratacoes.ARodar) { status = "Onze: espera que as contratações acabem de ler o save e clica outra vez."; return; }
        long save = Escalacao.SaveMaisRecente();
        if (save != 0 && save == Escalacao.SaveLido && Escalacao.Lista.Count > 0 && Escalacao.ContaAtual() && (!Plugin.InstruirRival || File.Exists(Path.Combine(Plugin.Pasta, "escalacao-adversario.txt"))))
        {
            status = "Onze: a ver se a sugestão ainda é a de hoje...";
            Semana.LerHoje(d =>
            {
                if (d?.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) != Escalacao.Data) { CalcularOnze(true); return; }      // os dias passaram: lê o estado de hoje
                Escalacao.GravarLugares((ok, mudou) => { if (ok && !mudou) PorOnze(); else CalcularOnze(true); });   // tática mexida desde então: refaz a conta
            });
            return;
        }
        CalcularOnze(true);
    }

    bool porNoFim; long saveVisto = -1; float proximoSave;
    void CalcularOnze(bool por)
    {
        porNoFim = por;
        if (por) status = "Onze: a ler os jogadores (uns segundos se o save já foi lido)...";
        Escalacao.Calcular(erro =>
        {
            if (!porNoFim) { if (erro == null && Plugin.EscalarSozinho) PorSozinho(); else { onzeAPor = false; if (erro != null && Time.unscaledTime < esperaOnzeAte) Avisar("TREINO VAZ: não escalei a equipa", erro, 12f); } return; }
            porNoFim = false; status = erro ?? "Onze calculado, a pôr na tática...";
            if (erro == null) PorOnze();
        });
    }

    // ---------------- v1.21.0: propostas por jogadores listados ----------------
    float proximaProposta = 30f;
    void VerPropostas()
    {
        float t = Time.unscaledTime;
        if (!Plugin.ResponderPropostas || t < proximaProposta) return;
        proximaProposta = t + 8f;
        if (ocupado || emCiclo || Propostas.ACorrer) return;
        Propostas.Pendentes(n =>
        {
            if (n <= 0 || ocupado || emCiclo || Propostas.ACorrer || Partida.Impede() != null) return;
            Propostas.Tratar(false, r => { if (r.Length > 0) Avisar("DIRETOR: propostas por jogadores teus", r, 15f); });
        });
    }

    // ---------------- v1.17.0: onze sem botão ----------------
    string diaEscalado = ""; bool onzeSozinho;

    /// Uma vez por dia de jogo: o que mudares à mão (ou desfizeres) nesse dia fica como o deixaste.
    void PorSozinho(int vez = 0)
    {
        if (!Plugin.EscalarSozinho || Escalacao.Data == diaEscalado) { onzeAPor = false; return; }
        if (ocupado || emCiclo) { if (vez < 360) Dados.Depois(0.5f, () => PorSozinho(vez + 1)); else onzeAPor = false; return; }
        string impede = Partida.Impede();
        if (impede != null)
        {
            Plugin.Log.LogInfo("[Treino] onze sozinho: não mexi, " + impede);
            if (vez < 60) Dados.Depois(0.5f, () => PorSozinho(vez + 1));      // o jogo pode estar só a processar
            else onzeAPor = false;
            return;
        }
        diaEscalado = Escalacao.Data; onzeSozinho = true;
        PorOnze();
    }

    /// v1.14.0: assim que gravas, calcula o onze em segundo plano. O botão depois só tem de o pôr na tática.
    void AnteciparOnze(float t)
    {
        if (!Plugin.AnteciparOnze || t < proximoSave) return;
        proximoSave = t + 3f;
        long save = Escalacao.SaveMaisRecente();
        if (saveVisto < 0)
        {
            saveVisto = save; Falhas.Tentar("ler o onze guardado", Escalacao.Ler);
            // v1.24.0: deixa o save já lido ao abrir o jogo; se já estiver, sai logo
            if (save != 0) Contratacoes.Executar(Escalacao.Script, Contratacoes.Aquecer, (_, e) => Plugin.Log.LogInfo("[Treino] save lido de antemão: " + (e ?? "pronto")));
            return;
        }
        if (save != 0 && save == saveVisto) DiretorSemanal(save);
        if (save == 0 || save == saveVisto || ocupado || Escalacao.ACalcular || Contratacoes.ARodar) return;
        if (System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - save < 4000) return;      // ainda pode estar a gravar
        saveVisto = save;
        if (save != Escalacao.SaveLido || !Escalacao.ContaAtual()) CalcularOnze(false);
    }

    // ---------------- v1.16.0: diretor ----------------
    long diretorSave;

    /// Uma vez por semana de jogo, depois de o onze estar lido, faz o relatório do diretor sem interromper nada.
    void DiretorSemanal(long save)
    {
        if (Plugin.DiasDiretor <= 0 || save == diretorSave || ocupado || emCiclo || Escalacao.ACalcular || Contratacoes.ARodar || Contratacoes.DiretorARodar || Escalacao.SaveLido != save) return;
        diretorSave = save;                 // uma tentativa por save, corra bem ou mal
        if (Diretor.Data == null) Diretor.Ler();
        if (Diretor.Vence(Escalacao.DataSave, Plugin.DiasDiretor)) RodarDiretor();
    }

    /// v1.23.0: cumpre as ordens do diretor (pôr à venda, emprestar, tirar da lista) assim que o jogo deixar.
    void Vender(int vez = 0)
    {
        if (ocupado || emCiclo || Vendas.ACorrer || Partida.Impede() != null) { if (vez < 60) Dados.Depois(5f, () => Vender(vez + 1)); return; }
        Vendas.Executar(Vendas.LerOrdens(), false, r => { if (r.Length > 0) Avisar("DIRETOR: lista de transferências", r, 15f); });
    }

    void VerEvolucao() { if (ocupado) return; relatorio.Clear(); relatorio.AddRange(Diretor.PlanoDeEvolucao()); topo = 0; verTopo = verOnze = false; }

    void MostrarDiretor() { relatorio.Clear(); relatorio.AddRange(Diretor.Linhas); topo = 0; }

    void RodarDiretor()
    {
        if (Contratacoes.DiretorARodar) return;
        Plugin.Log.LogInfo("[Treino] diretor: a ler o save");
        Contratacoes.Executar(Diretor.Script, "diretor.txt", (linhas, erro) =>
        {
            if (erro == null)
            {
                Diretor.Ler();
                if (!ocupado) MostrarDiretor();
                Avisar("DIRETOR: análise da semana pronta", Diretor.Aviso, 15f);
                // v1.24.0: o relatório já deixa a lista de contratações pronta, com a mesma leitura do save
                Contratacoes.LerTopo();
            }
            if (erro == null && Plugin.ResponderPropostas) Vender();
            Plugin.Log.LogInfo("[Treino] diretor: " + (erro ?? $"relatório de {Diretor.Data} pronto, {Diretor.Linhas.Count} linhas"));
        }, true);
    }

    /// Se um ciclo de treino estiver a correr, espera que acabe (até 3 minutos) para não misturar as duas coisas.
    void PorOnze(int vez = 0)
    {
        if (ocupado) { if (vez < 360) Dados.Depois(0.5f, () => PorOnze(vez + 1)); else status = "Onze calculado, mas o treino ainda está a correr. Clica outra vez no fim."; return; }
        ocupado = true; float t0 = Time.unscaledTime;
        if (Escalacao.Lista.Count == 0) Escalacao.Ler();
        // v1.15.0: com o onze na tática, dá também as instruções ao adversário
        Escalacao.Aplicar(p => status = p, s =>
        {
            Plugin.Log.LogInfo($"[Treino] TEMPO: pôr o onze e o banco {Time.unscaledTime - t0:0.0} s.");
            FimOnze(s);
            if (Plugin.InstruirRival && s.StartsWith("ONZE NA TÁTICA")) InstruirAdversario(false, s);
        });
    }
    string rival = "";
    void InstruirAdversario(bool soLer, string antes = null)
    {
        if (ocupado) return;
        ocupado = true; status = "Adversário: a ler o onze previsto...";
        void Acabar(string r) { rival = r; if (antes != null) Plugin.Log.LogInfo("[Treino] " + r); FimOnze(antes == null ? r : antes + (r.Contains("confirmadas") && !r.Contains("não ficaram") ? " Adversário: instruções dadas." : " Adversário: vê a nota em baixo.")); }
        ComTatica(t =>
        {
            if (t == null) Acabar("ADVERSÁRIO: o jogo não entregou a tática, não dei instruções.");
            else if (soLer) Adversario.SoLer(t, Acabar);
            else Adversario.Aplicar(t, p => status = p, Acabar);
        });
    }
    static void ComTatica(System.Action<SI.Core.TypedValue> feito) => Leitor.Equipes(l =>
    {
        var eq = l.FirstOrDefault(x => x.Principal);
        if (eq == null) feito(null); else Tatica.Referencia(eq, feito);
    });

    void DesfazerOnze()
    {
        if (ocupado) return;
        ocupado = true; status = "A desfazer o onze...";
        if (!Adversario.PodeDesfazer) { Escalacao.Desfazer(FimOnze); return; }
        ComTatica(t =>
        {
            if (t == null) { FimOnze("Onze: o jogo não entregou a tática."); return; }
            Adversario.Desfazer(t, r => { rival = r; if (Escalacao.PodeDesfazer) Escalacao.Desfazer(s => FimOnze(s + " " + r)); else FimOnze(r); });
        });
    }
    void FimOnze(string s) { ocupado = false; onzeAPor = false; if (onzeSozinho) Avisar("TREINO VAZ: equipa para " + Escalacao.Jogo, (Escalacao.Frase != "" ? Escalacao.Frase + ". " : "") + s, 12f); status = s; Plugin.Log.LogInfo("[Treino] " + s); }

    /// v1.27.0: custo real de cada sugestão, lido das folhas de proposta e de contrato do jogo. Não envia nada.
    void VerCompras()
    {
        Contratacoes.LerTopo();
        if (Contratacoes.Topo.Count == 0) { copiado = "Compras: ainda não há sugestões."; return; }
        copiado = "A ler as propostas (não envio nada)...";
        Compras.Ver(Contratacoes.Topo.ToList(), s => { copiado = s; Plugin.Log.LogInfo("[Treino] " + s); });
    }

    /// Abre a ficha e fecha o painel para ela se ver. Se não der, deixa o nome copiado e diz porquê.
    void AbrirFicha(Contratacoes.Sugestao s)
    {
        copiado = $"A abrir a ficha de {s.Nome}...";
        Ficha.Abrir(s.Id, s.Nome, erro =>
        {
            if (erro == null) { copiado = ""; aberto = false; return; }
            Plugin.Log.LogWarning($"[Treino] ficha de {s.Nome}: {erro}");
            GUIUtility.systemCopyBuffer = s.Nome;
            copiado = $"Não abri: {erro}. O nome ficou copiado: cola (Ctrl+V) na pesquisa do jogo.";
        });
    }

    /// v1.9.0: sugestões de contratação para a tática ativa, a partir do último save gravado.
    void Contratar()
    {
        if (Contratacoes.ARodar) return;
        Plugin.Log.LogInfo("[Treino] contratações: a ler o save");
        string antes = status;
        status = "Contratações: a ler o último save gravado (uns 20 s, podes continuar a jogar)...";
        Contratacoes.Rodar((linhas, erro) =>
        {
            if (!ocupado) { relatorio.Clear(); relatorio.AddRange(linhas); topo = 0; }
            if (erro == null) { Contratacoes.LerTopo(); verTopo = true; verOnze = false; aberto = true; }
            status = erro ?? (ocupado ? antes : "Contratações prontas. Lista completa: contratacoes.txt (Abrir pasta).");
            Plugin.Log.LogInfo("[Treino] contratações: " + (erro ?? linhas.Count + " linhas"));
        });
    }

    void Diagnostico()
    {
        Plugin.Log.LogInfo("[Treino] Diagnostico");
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
                        sb.AppendLine($"  NATRIB\t{j.Atributos.Count}");
                        sb.AppendLine("  ATRIB\t" + string.Join(" | ", j.Atributos.Select(a => $"{a.Nome}={a.Valor}({a.CategoriaBruta})")));
                    }
                    Dados.Depois(0.1f, () => Proxima(i + 1));
                });
            }
        });
    }

    void Fim(string s) { status = s; ocupado = false; relatorio.Add(s); Plugin.Log.LogInfo("[Treino] " + s); }

    static string Defeito(Jogador j) => Leitura.Defeito(j.Nome, j.Atributos.Select(a => a.Valor).ToList());
    static string Vazio(string s) => string.IsNullOrWhiteSpace(s) ? "(nenhum)" : s;
    static string Corta(string s, int n) => s.Length <= n ? s : s.Substring(0, n) + "…";
    static string Csv(params string[] c) => string.Join(";", c.Select(x => (x ?? "").Replace(";", ",").Replace("\n", " ")));

    static void GravarHistorico(List<string> linhas)
    {
        string arq = Path.Combine(Plugin.Pasta, "historico.csv");
        if (!File.Exists(arq))
            File.WriteAllText(arq, "data;equipe;jogador;idade;posicao;funcao;nota_treino;condicao;risco;foco_antes;foco_depois;intensidade_antes;intensidade_depois;atributos\n", Encoding.UTF8);
        File.AppendAllLines(arq, linhas, Encoding.UTF8);
    }
}
