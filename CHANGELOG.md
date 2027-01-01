# Alterações

## 1.37.0 (01/01/2027)

**Dez evoluções: crescimento, mentoria, treinadores e joias.** Previsão por jovem com o que o trava, tirada de dois saves (é estimativa). Quem já pode ter minutos no principal sobe do Sub-20 primeiro. Mentores escolhidos pelo profissionalismo do save. Foco individual pesa o que rendeu a jogadores da mesma idade noutras carreiras. Promessas 180+ ao nosso alcance no topo, com a data em que podem vir, e sem textos do clube antigo. Relatório diz que treinador pôr em cada área, que joias renovar cedo e quando pedir melhorias à direção. Novo registo aprender.txt: anota o formato dos comandos do jogo ainda desconhecidos (chamar de volta, contratar, renovar, treinadores, direção) quando o utilizador os usa; não envia nada.

## 1.36.1 (01/01/2027)

**O script dos empréstimos faltava na cópia pública.** emprestimos.py e o teste dele não estavam na lista de ficheiros a publicar e o relatório do diretor não corria a partir do repositório. O envio passa a parar se algum script ficar de fora. O plugin é o mesmo da 1.36.0.

## 1.36.0 (01/01/2027)

**Semana do Sub-20 para crescer e empréstimos só para onde o jogador joga.** Medido entre dois saves com 3.516 jovens de clubes com minutos gravados: quem joga 60% ou mais sobe cerca de três a cinco vezes mais por mês; abaixo de 15% dos minutos não se nota. A Dupla intensidade não mostrou ganho em 5.464 medições, por isso o plugin continua a ouvir o fisio. Na tabela oficial, as sessões táticas não treinam atributos: o Sub-20 passa a ter uma por semana e o resto é desenvolvimento e bola; a equipa principal troca parte delas quando todas as áreas táticas estão em 60 ou mais. O diretor passa a emprestar quem tem 19 a 23 anos, potencial para o nosso nível e não joga, antes de pensar em vender, e o plugin só aceita clubes onde é provável que jogue (em 641 emprestados, jogaram 83% dos melhores da posição e 15% dos que tinham três à frente). O painel mostra como estão os emprestados e quais não jogam. As metas de minutos subiram para 35, 45 e 60%. Por provar no jogo: o número do clube que propõe e a semana nova do Sub-20.

## 1.35.6 (01/01/2027)

**O diretor parava e os erros que devolviam nada ou zero passam a ver-se.** No save de 17/03/2026 o leitor encontrou a tabela dos clubes no sítio errado: 47.293 de 47.294 vieram sem reputação e o relatório do diretor parava, só com uma linha no log. Agora recomeça a procura e, se mesmo assim faltar, avisa. Revistos os catch que devolviam null, 0, false ou lista vazia: os perigosos passam por Falhas.cs, os outros têm o motivo escrito e um teste trava os novos. O histórico de evolução deixa de ser apagado depois de uma leitura falhada; sem ligar jogadores a fichas o diretor pára em vez de escrever preços mínimos vazios; se não se sabe se há jogo, o treino espera um minuto. Os avisos dos scripts chegam ao painel. Corrige o alarme falso de escalacao-aquecer.txt da 1.35.5. Provado com dois saves reais; por provar no jogo.

## 1.35.5 (01/01/2027)

**As falhas de leitura e gravação deixam de ser silenciosas.** Havia 48 erros apanhados e calados. Os que mexem em dados passam agora por Falhas.cs: vão para o log, para o painel enquanto durarem e para a auditoria; os graves avisam no ecrã. Uma memória que existe mas não se conseguiu ler deixa de ser regravada vazia, e a gravação só troca o ficheiro quando o novo está completo. Sem ler os preços mínimos, o plugin não responde a propostas. Os testes repetem 24 leituras reais de partidas e falham se aparecer um catch vazio sem motivo escrito. Os avisos no ecrã estão por provar em jogo. Ideias adaptadas do ECC (affaan-m, MIT).

## 1.35.4 (31/12/2026)

**Prazo de inscrição fechado e jogos sorteados depois do save.** O ESCALAR ONZE pôs a titular um jogador não inscrito (Léo Maná, quartos do Paulista, 22/02/2026). Duas causas: só se conhecia o sinal 19, e com o prazo fechado o jogo usa o 10; e o calendário vinha do save, que não tinha o jogo sorteado depois, por isso a conta foi feita para o adversário seguinte. Agora o próximo jogo é lido do próprio jogo. Provado na conta com o save real; a leitura ao vivo está por provar.

## 1.35.3 (31/12/2026)

**Lesões com a tática aberta e limite na regra dos jovens.** As trocas automáticas ficaram provadas em jogo com a 1.35.2 (COR 3-0 SAN, 08/02/2026): duas ao intervalo e duas aos 80', confirmadas e cumpridas. Quando alguém se lesiona é o próprio jogo que abre a tática, e o plugin ficava à espera do treinador: agora dá-lhe 8 segundos e, se ninguém mexer, troca só o lesionado (por provar em jogo). A regra dos três jovens deixa de escolher quem afunda o posto e nunca mexe na baliza: tinha posto o guarda-redes suplente, 47 pontos abaixo do titular.

## 1.35.2 (31/12/2026)

**A troca automática ficava feita e era cancelada.** Contra o FLA (01/02/2026) o plugin pôs os dois jogadores certos e cancelou logo a seguir: o jogo não diz quem está num lugar onde houve troca, e a releitura tomava isso por falha. Agora só esses lugares podem vir vazios; os outros têm de bater certo e quem sai não pode lá estar. O onze de partida vem da própria partida, para a segunda ronda também funcionar. Confirmar e cancelar passam a ser feitos pelo painel do jogo, que deixava de fechar. Também deixa de convocar quem está emprestado pelo adversário e não o pode defrontar (Allan). A confirmação automática continua por provar em jogo.

## 1.35.1 (31/12/2026)

**As trocas automáticas não viam o banco.** Na primeira partida com a 1.35.0 (28/01/2026) o plugin leu 11 em campo e 0 no banco e não trocou ninguém: o jogo dá lugar -1 a todos os suplentes que ainda não entraram, e o código tomava-os por jogadores que já tinham saído. Agora o papel vem de ser suplente, ter entrado ou ter saído, e o lugar de cada suplente é lido na tática da partida. Se a tática estiver aberta, volta a tentar em vez de perder a janela; o comando 'partida trocar' repete a tentativa. O teste novo usa os números dessa partida. A execução da troca continua por provar em jogo.

## 1.35.0 (31/12/2026)

**Substituições automáticas durante a partida.** O plugin passa a fazer sozinho as trocas claras: abre a tática da partida, escolhe quem entra, relê os 11 lugares e só confirma se estiverem certos; caso contrário cancela e avisa. Só mexe com os dados completos, nunca com a tática aberta pelo treinador, e deixa para ele quem está a decidir um jogo por resolver. Desliga-se em Partida/TrocarSozinho. O formato foi visto numa troca feita à mão; falta provar a execução numa partida. Também segura o botão Continuar enquanto calcula o onze do dia, para não se entrar em campo com a equipa antiga.

## 1.34.0 (31/12/2026)

**Aviso de substituições durante a partida.** O plugin lê a partida aberta (relógio, resultado, condição, nota, cartões e lesões) e avisa quem tirar e quem pôr ao intervalo, aos 55, 68 e 80 minutos, e logo que alguém se lesione. Só avisa: não troca ninguém. A escolha de quem entra usa o nível de cada jogador em cada lugar da tática, escrito pelo escalar.py em substituicoes.txt. Guarda uma troca para uma lesão até aos 80 minutos e não gasta paragem ao intervalo. Falta provar o aviso numa partida. Corrige também a aprendizagem do treino: um salto de atributos de uma semana para a outra já não conta como evolução, e numa carreira nova a linha de base já não fecha em dois ciclos.

## 1.33.1 (31/12/2026)

**Cortes do risco de lesão acertados com o ecrã do jogo.** A 1.33.0 tratava 275 como risco muito alto. Comparado com o ecrã Análise de Risco, o plantel todo no mesmo dia (18/01/2026): 83 a 87 é fraco, 165 a 194 é elevado e 275 é alto. Quase todos os titulares ficam em 275 no dia a seguir a um jogo, por isso iam todos para Meia Intensidade. Agora risco alto só tira a Dupla e Meia fica para muito alto (corte estimado em 330, ainda não visto no ecrã). No onze, risco alto só avisa.

## 1.33.0 (31/12/2026)

**Ciclo de treino à segunda-feira, com o jogo parado, e risco de lesão lido na escala certa.** Visto em três partidas do Paulista. O ciclo contava 7 dias desde o último, por isso ficava preso a meio da semana: agora volta à segunda-feira. Começava com o jogo ainda a passar os dias e lia só parte da equipa: agora espera que o jogo pare e, enquanto trabalha, o botão Continuar não recebe cliques (no máximo 3 minutos). O risco de lesão era lido de 0 a 4, mas o jogo usa um número sem teto (275 = muito alto, 165 = alto, 84 = abaixo da média): agora limita a Dupla Intensidade e pesa na escolha do onze, tal como o teste físico. O banco vazio, ou com o lugar de quem foi vendido, passa a ser preenchido. O aviso de inscrição diz primeiro quem é o melhor de fora. Se muitas mudanças de treino não pegam, o relatório explica porquê.

## 1.32.1 (31/12/2026)

**ESCALAR ONZE aceita táticas com alas recuados.** O rótulo Ala serve para os médios-ala e para os alas recuados, mas a conferência antes de mexer na equipa só aceitava os primeiros. Toda a tática com alas recuados era recusada com o aviso de que não era a do save, e gravar outra vez não resolvia. A regra passou para LugaresRegra, com testes que usam as posições devolvidas pelo jogo.

## 1.32.0 (31/12/2026)

**Carreira nova com a tática vazia e painel separado por carreira.** Numa carreira nova o onze está vazio e o plugin só contava lugares com jogador: lia zero lugares e dizia que não conseguia ler a tática. Passa a contar um lugar vazio desde que o jogo diga a posição, e a mensagem explica o que fazer se não disser. As sugestões, os mínimos de propostas e as ordens de venda passavam de uma carreira para a outra; agora cada uma tem os seus, guardados e trazidos de volta ao mudar de save. Testado fora do jogo, falta provar no jogo.

## 1.31.0 (26/12/2026)

**Ciclo de treino e conta do onze mais rápidos.** Medido ao vivo: um ciclo levava cerca de 80 s, 40 deles em conversas feitas uma a uma e 25 a ler as equipas e a gravar as semanas em fila. A equipa seguinte passa a ser lida enquanto o calendário abre, a verificação lê duas equipas ao mesmo tempo e as conversas perdem as pausas mortas, com as mesmas garantias. Leitura antecipada incompleta é relida como antes, e uma conversa que não abra é tentada outra vez. A conta do onze com o save já lido desceu de 2,8 para 1,7 s, com resultado igual em todos os ficheiros. O ganho do ciclo ainda está por medir no jogo; cada fase passa a escrever o seu tempo no registo.

## 1.30.0 (26/12/2026)

**Avisar antes do prazo quem está por inscrever.** Dois reforços ficaram um mês sem poder jogar porque ninguém reparou que não estavam inscritos. Uma vez por dia de jogo o plugin lê as folhas de inscrição e avisa quem falta, quantos dias restam, que limites estão cheios e quem pode ceder o lugar (guarda-redes por guarda-redes, o de menor nível). Repete o aviso todos os dias nos últimos três. Só lê: a inscrição continua a ser feita pelo treinador.

## 1.29.2 (26/12/2026)

**Não escalar quem não está inscrito na competição.** O jogo deixa pôr na tática um jogador por inscrever, mas não o deixa jogar: um guarda-redes contratado em janeiro foi escalado e ficou com 0 minutos. O plugin passa a ler esse aviso, deixa-o fora do onze e do banco e diz no painel quem falta inscrever.

## 1.29.1 (26/12/2026)

**Refazer o onze quando a conta é mais nova do que a sugestão guardada.** Na primeira abertura da 1.29.0, com o mesmo save, dia e tática, o botão ESCALAR ONZE reaproveitou a sugestão da versão anterior e o plano de evolução nunca foi escrito. Agora a sugestão só é reaproveitada se for mais recente do que os scripts e se o plano existir.

## 1.29.0 (26/12/2026)

**Plano de evolução e rotação conforme a força do adversário.** Os jovens com mais potencial cresciam pouco porque quase não jogavam: jogavam sempre os melhores, fosse quem fosse o adversário. Agora cada jogador até aos 24 anos tem uma meta de minutos e um destino (onze, banco, camadas jovens ou empréstimo). Contra adversários fortes joga a força total, sem a regra dos três jovens; contra médios entram até 2 jogadores do plano e contra fáceis até 4, sempre com um limite de xG perdido por jogo e de diferença para o titular. A mentoria e a promoção dão prioridade a quem tem mais a crescer. Cada save deixa uma fotografia da habilidade para se ver quem sobe. As metas e as fronteiras são escolhas, não foram medidas.

## 1.28.1 (26/12/2026)

**Não escalar quem está na seleção nem voltar a escalar depois da partida.** O jogo deixa pôr na tática quem está ao serviço da seleção e o plugin não olhava para esse aviso: em 15/01/2028 pôs na baliza um guarda-redes que estava com a seleção até 24/01. Agora fica de fora até à data de regresso que o jogo indica, também quando o onze é escolhido dias antes. No mesmo dia, ao acabar a partida, o plugin achou que ainda faltava escalar e pôs dez reservas por causa do cansaço do jogo: agora, com a partida aberta ou depois de se usar o botão, já não escala sozinho nesse dia. Inclui testes da seleção com os avisos reais do jogo. As duas correções ainda por ver no jogo.

## 1.28.0 (26/12/2026)

**Onze antecipado com a condição do dia do jogo, lugares vazios e semana sem leituras de reservas.** O onze escolhido dias antes usava o cansaço do momento e punha reservas: em 09/01/2028 deixou de fora oito titulares para um jogo a 15/01, quando já estavam acima de 90%. Agora prevê a recuperação até ao jogo (78% do cansaço sobra por dia, medido no jogo); com os dados reais desse dia escolhe os mesmos onze que escolheria no dia da partida. Um jogador vendido ou emprestado deixava o lugar vazio e o plugin recusava-se a escalar: agora reconhece a tática pelos outros lugares e preenche-o. A eficácia tática mede quem está no onze, por isso a semana de treino ia atrás de quedas que não existiam: leituras com menos de sete habituais ficam de lado, e uma queda brusca só conta à terceira leitura. O histórico guarda sempre o que o jogo mostrou. Inclui testes. Preencher lugares vazios e a contagem de habituais ainda por ver no jogo.

## 1.27.2 (26/12/2026)

**Folga no preço mínimo dos jogadores protegidos.** A percentagem mínima de quem tem um preço fixado sai do valor no save, mas a proposta é comparada com o valor ao vivo no jogo, que pode ser mais baixo. Volta a ser pelo menos 150% e leva 15% de folga, para nunca sair abaixo do preço decidido. Só muda o script do diretor; o plugin continua na 1.27.1.

## 1.27.1 (26/12/2026)

**Vender ao valor de mercado com a conta negativa e não acreditar em preços simbólicos.** Um titular já posto à venda só saía por 110% do valor, enquanto o relatório dizia 90%: com a conta negativa e a cair, passa a valer 90%. Quem o relatório manda ouvir propostas passa a ter o mesmo mínimo nos dois lados (125%). Provado no jogo, o custo real das compras mostrou outro erro: a folha abre com um valor simbólico em alguns jogadores (R$1,7M por quem vale pelo menos R$120M). Agora conta o mínimo da avaliação, menos em quem acaba contrato. Inclui três testes. A correção dos preços ainda está por ver no jogo.

## 1.27.0 (26/12/2026)

**Custo real das compras, só para ver.** O botão VER CUSTO REAL lê a proposta de compra e o contrato de cada sugestão e diz se cabe na verba e na folga de salários. Não envia nada ao jogo. Tem contas próprias porque o aviso de orçamento do jogo disse que R$132,5M cabiam numa verba de zero. Um jogador em fim de contrato deixa de aparecer como 'de graça': conta o prémio de assinatura, o agente e o que a direção não autoriza. Com um dado em falta nunca diz que cabe. Inclui oito testes. Ainda por ver no jogo.

## 1.26.1 (26/12/2026)

**O comando explorar aceita contextos.** A folha da proposta de compra veio vazia: o jogo só a entrega a quem disser quem propõe, o clube comprador, o vendedor e o clube-alvo. O comando de diagnóstico passa a aceitar linhas '@Nome=caminho', que leem um valor e o dão às leituras seguintes. Continua a ser só leitura. Ainda por ver no jogo.

## 1.26.0 (26/12/2026)

**Não recusar quem só pede informações.** Um clube pode sondar um jogador sem fazer proposta, e o plugin recusava por não conhecer esse tipo. Aconteceu em 03/01/2028 com um jogador que não está à venda, mas a regra faria o mesmo a quem está para sair e podia afastar um comprador. Agora só recusa se o mínimo do jogador for acima de 100% do valor; nos outros casos não responde e avisa. O comando de diagnóstico 'explorar' passa a aceitar o número de qualquer jogador, para aprender o formato da proposta de compra só a ler. Inclui três testes. Ainda por ver no jogo.

## 1.25.2 (26/12/2026)

**Esperar por todas as equipas e pelos seus nomes.** Com o jogo ocupado, a lista de equipas ou os nomes vinham vazios. O histórico ficava com nomes como 'Equipe 1', o menu do calendário não encontrava a equipa e, em 01/01/2028, o Sub-19 e o Girona B ficaram sem ciclo de treino. Agora o treino tenta cinco vezes e, se ainda faltar alguma coisa, não mexe em nada e volta dois minutos depois. As linhas antigas passam para a equipa verdadeira, descoberta pelos jogadores, com cópia guardada. O onze do dia do jogo não espera por isto. Ainda por ver no jogo.

## 1.25.1 (26/12/2026)

**Ouvir o fisioterapeuta no mesmo dia.** O fisioterapeuta só recusa uma intensidade depois de ela ser posta. O plugin via a recusa na releitura, mas só baixava o jogador no ciclo seguinte: em 18/12/2027 foram 11 jogadores uma semana na intensidade errada. Agora baixa-os logo na verificação, no máximo duas vezes por jogador, e volta a reler para confirmar. A fotografia do dia passa a guardar a intensidade final, para a aprendizagem não contar como Dupla quem treinou em Normal. Ainda por ver no jogo.

## 1.25.0 (26/12/2026)

**Memória por carreira e aprendizagem que volta a andar.** Todas as carreiras usavam os mesmos ficheiros: um teste começado em 2030 numa delas ficou à espera de 2030 na outra, que ia em 2027, e a aprendizagem parou. Agora cada carreira (clube e treinador) tem a sua pasta, e os dados antigos são copiados só para a carreira a que pertencem. Se o save voltar atrás, o que foi escrito depois dessa data é retirado, com cópia guardada. Um teste marcado para o futuro é anulado e o valor antigo volta. Jogadores mal lidos (sem nome ou sem atributos) não recebem decisões nem entram nas contas: um ciclo chegou a medir +602 atributos por mês por causa disso. Inclui os primeiros testes automáticos. Ainda por ver no jogo.

## 1.24.1 (26/12/2026)

**Empréstimos, equipa B e jogadores com preço mínimo.** O empréstimo usa a opção 2 do jogo e não a 1, por isso falhava sempre. Os jogadores da equipa B passam a contar como do clube. Quem tem preço mínimo definido nunca vai para a lista, porque estar listado baixa o preço. Pôr e tirar da lista de venda ficou confirmado no jogo; o empréstimo ainda não.

## 1.24.0 (26/12/2026)

**Escalação muito mais rápida.** O save lido fica guardado e só se volta a ler quando muda: a conta do onze caiu de 55 para 4,4 segundos com o mesmo resultado. As trocas seguem todas e são confirmadas no fim. Em dia de jogo o treino espera pelo onze, porque antes passava à frente e a partida abria primeiro. O diretor e as contratações partilham uma só leitura (de 93 para 62 segundos).

## 1.23.0 (26/12/2026)

**Listas de venda e empréstimo sem abrir o ecrã.** O plugin monta a folha do jogo em segundo plano e relê o estado para confirmar. Ainda por provar no jogo.

## 1.22.0 (26/12/2026)

**Mínimo por jogador nas propostas.** O diretor calcula um mínimo para cada um, porque uma percentagem única vendia barato os mais valiosos. Sem leitura segura, recusa.

## 1.21.0 (26/12/2026)

**Resposta a propostas por jogadores listados.** Compara cada proposta com o valor do jogador e aceita ou recusa, com registo de cada decisão.

## 1.20.0 (26/12/2026)

**Explorador de dados do jogo.** Comando de diagnóstico, só de leitura, que segue listas e mostra as propriedades de cada referência.

## 1.19.0 (26/12/2026)

**Escalar no dia do jogo sem gravar.** O onze usa o estado de hoje lido do jogo. A gravação automática foi retirada: o plugin nunca grava a carreira.

## 1.18.0 (26/12/2026)

**Leitura do estado dos jogadores ao vivo.** Condição, ritmo, lesões e suspensões passam a poder vir do jogo aberto, e não do último save.

## 1.17.0 (26/12/2026)

**Onze sem botão.** Põe o onze sozinho, uma vez por dia de jogo. Nunca mexe durante uma partida ou enquanto o jogo processa.

## 1.16.0 (26/12/2026)

**Relatório semanal do diretor.** Avalia o plantel inteiro uma vez por semana de jogo: quem vender, emprestar, renovar ou usar mais. Só mostra, não mexe em nada.

## 1.15.3 (25/12/2026)

**Instruções enviadas uma de cada vez.** Quando chegavam várias no mesmo instante o jogo só aceitava a primeira. Passam a ir espaçadas e são confirmadas numa releitura.

## 1.15.2 (25/12/2026)

**Forma de escrita das instruções ao adversário.** Acerta o formato das instruções com base no que foi gravado e para se o jogo mudar outra caixa.

## 1.15.1 (25/12/2026)

**Gravador de valores para aprender formatos do jogo.** Ferramenta de diagnóstico, só ligada por comando, que regista os valores que o jogo escreve ao mexer numa caixa.

## 1.15.0 (25/12/2026)

**Instruções ao adversário.** Lê o onze previsto do rival e escolhe pressão, marcação e desarme para cada jogador.

## 1.14.0 (25/12/2026)

**Onze calculado logo depois de gravar.** A conta corre em segundo plano quando há um save novo, para o botão não ter de esperar.

## 1.13.2 (25/12/2026)

**Pôr o onze na tática.** Troca os jogadores lugar a lugar e confirma cada um. O lugar passa a ir dentro da escolha: fora dela o jogo assumia sempre o lugar 0.

## 1.12.0 (25/12/2026)

**Sugestão de onze e banco.** Calcula o melhor onze para o próximo jogo, com pelo menos 3 jovens da casa, e mostra quem não pode começar e porquê.

## 1.11.1 (24/12/2026)

**Ficha abre com a referência certa.** A referência passa a ser copiada de um jogador que o jogo já aceita, trocando só o número.

## 1.11.0 (24/12/2026)

**Abrir a ficha do jogador com um clique.** O plugin envia ao jogo o mesmo evento de quando se clica num nome, para não ser preciso copiar e procurar.

## 1.10.2 (24/12/2026)

**Painel abre nas indicações de jogadores.** A informação mais procurada passa a ser a primeira; o relatório do treino fica a um clique.

## 1.10.1 (24/12/2026)

**Teclado e rato voltam a responder no painel.** O FM27 só usa o Input System novo do Unity, por isso os cliques do painel antigo não chegavam. A entrada passa a ser lida diretamente do sistema novo.

## 1.9.0 (24/12/2026)

**Sugestões de contratação a partir do save.** Um script Python, fora do jogo e com prioridade baixa, lê o último save e sugere reforços para a tática ativa. O ciclo passa a esperar quando não há jogadores carregados, em vez de correr vazio.

## 1.8.0 (14/12/2026)

**Treino, conversas e semana automáticos.** Primeira versão com histórico guardado. A cada ciclo o plugin lê os jogadores, escolhe foco, intensidade e função de treino, conversa com quem merece elogio ou crítica e monta a semana. No fim relê o jogo para confirmar o que mudou.
