# Treino Vaz

Plugin para o Football Manager 27 que trata, em segundo plano, de parte do trabalho da equipa técnica: treino, conversas, onze, instruções ao adversário e listas de transferências.

É um projeto pessoal, em português, feito para uma carreira real. Não tem ligação à Sports Interactive nem à SEGA.

## O que faz

| Área | O que acontece |
|---|---|
| Treino | Escolhe foco, intensidade e função de cada jogador e monta a semana |
| Conversas | Elogia ou critica o treino conforme as notas |
| Onze | No dia do jogo escolhe onze e banco com a condição e as lesões do momento: os melhores contra os fortes, minutos para quem precisa de crescer contra os outros |
| Evolução | Mostra quanto falta a cada jogador para o potencial, os minutos de que precisa e o que fazer com ele |
| Inscrições | Avisa antes do fim do prazo quem está por inscrever e quem pode ceder o lugar |
| Adversário | Dá instruções de pressão, marcação e desarme aos jogadores rivais |
| Diretor | Faz um relatório semanal: quem vender, emprestar, renovar ou contratar |
| Propostas | Responde às propostas por jogadores do clube, com um mínimo por jogador |

O plugin nunca grava o jogo.

## Como está organizado

- `*.cs`: o plugin (BepInEx, C#). `Plugin.cs` é a entrada; `Dados.cs` lê e escreve valores do jogo.
- `escalacao/escalar.py`: calcula o onze a partir do save.
- `escalacao/evolucao.py`: plano de evolução, força do adversário e limites da rotação.
- `diretor/`: relatório semanal e ordens de venda e empréstimo.
- `contratacoes/contratar.py`: procura reforços para a tática ativa.

## Compilar

Precisas do Football Manager 27 com BepInEx (IL2CPP) já aberto uma vez, e do SDK do .NET.

```
dotnet build -c Release -p:FMDir="C:\caminho\do\Football Manager 27"
```

Copia `bin/Release/net6.0/TreinoVaz.dll` para `BepInEx/plugins/TreinoVaz/`.

Os scripts Python usam a biblioteca `fmsave` e módulos do FM27 Tactics Lab, que **não** estão aqui por serem de outros autores. Sem eles o treino funciona, mas o onze e o diretor não. Os caminhos por omissão (`C:\FM27\...`) mudam-se no ficheiro de configuração do plugin.

## Testes

As regras que não precisam do jogo (memória por carreira, datas, leituras recusadas e aprendizagem) têm testes:

```
dotnet run --project testes -c Release
```

Os testes também repetem partidas reais lidas no jogo (só números) e falham se houver um erro apanhado e calado sem o motivo escrito. Ideias adaptadas do [ECC](https://github.com/affaan-m/ECC) (MIT).

## O que está provado e o que não está

- Provado no jogo: treino, conversas, memória separada por carreira, baixar logo a intensidade que o fisioterapeuta recusa, onze e banco, instruções ao adversário, pôr e tirar jogadores da lista de venda, pôr na lista de empréstimos e a troca rápida (onze e banco em 2,1 segundos).
- Por provar no jogo: esperar por todas as equipas e pelos nomes delas quando o jogo está ocupado (1.25.2).
- Provado no jogo: respostas automáticas a propostas (uma venda aceite e recusas).
- Provado no jogo: ler o custo real das compras (`compras`, só leitura). Por provar: a correção dos valores simbólicos (1.27.1).
- Por provar no jogo: não recusar pedidos de informações por quem está para sair (1.26.0) e a escalação automática no dia do jogo com a ordem nova da 1.24.0.
- Por provar no jogo: o plano de evolução e a rotação conforme o adversário (1.29.0). As metas de minutos e as fronteiras fácil/médio/forte são escolhas, não medidas.
- Os pesos do nível de cada jogador são estimativas, não valores oficiais do jogo.

## O que não está neste repositório

Saves, dados extraídos do jogo, DLL compiladas e caminhos pessoais. As versões estão explicadas no [CHANGELOG](CHANGELOG.md).
