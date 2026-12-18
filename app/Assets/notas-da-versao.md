## 1.0.0.47 — 18/12/2026
- **Agentes, ao lado do terminal**: a pílula Agentes, ao lado da Consumo, abre um cartão com os agentes e subagentes que o Claude chamou na conversa, na ordem em que começaram. No topo fica o Claude, que brilha em laranja enquanto trabalha; embaixo, cada agente com o tipo na cor dele (Explore, Plan, o code review, os seus), o modelo, a descrição, a hora em que começou, quanto levou e quantos passos deu. O anel diz se ele está rodando, se terminou ou se parou, e, enquanto roda, o fio que o liga ao Claude anda e aparece a última ferramenta que ele usou. Com o projeto parado, o cartão mostra a última conversa dele. O cartão fica aberto ou fechado para todos os projetos, como o do consumo.

## 1.0.0.46 — 16/12/2026
- O terminal não fica mais parado no "Resume this session with" ao sair do Claude: em algumas sessões o Claude mostrava essa mensagem e não fechava, e o terminal ficava sem o aviso de encerrado e sem o Enter para retomar. Agora, se ele não fechar em 5 segundos depois de encerrar a sessão, o GTerm o encerra, e o terminal fica como numa saída normal: a conversa está gravada e o Enter a retoma. O `/clear` e o `/resume`, que trocam de sessão com o Claude aberto, não contam. Ao abrir esta versão, os hooks do Claude Code são atualizados sozinhos.

## 1.0.0.45 — 15/12/2026
- **A fonte do terminal como no Windows Terminal**: o tamanho passa a ser em pontos, como lá, e o 12 daqui fica igual ao 12 do Windows Terminal. Antes ele saía bem menor, e o prompt do oh-my-posh parecia sem negrito. O texto também passa a ser desenhado em tons de cinza, como no Windows Terminal, sem as franjas coloridas do ClearType. Como o número agora é em pontos, a fonte de quem já tinha um tamanho gravado fica maior: ajuste em Configurações → Terminal ou com Ctrl+- em cima do terminal (Ctrl+0 volta ao padrão, do tamanho de antes).

## 1.0.0.44 — 15/12/2026
- O terminal mostra certas as cores RGB com pouco vermelho e verde: o azul puro saía cinza, alguns azuis escuros saíam como outra cor da paleta, e um tom quase preto virava a cor padrão do texto. Vale para o texto e para o fundo, no prompt e nos programas que pintam com cores RGB.

## 1.0.0.43 — 15/12/2026
- O prompt do oh-my-posh sai como no Windows Terminal: o começo dele, que no tema paradox é um recorte escuro na faixa amarela, aparecia como um triângulo branco. O texto em vídeo inverso sem cor (a seleção do PowerShell, a barra do `less` e do `nano`) também passa a sair invertido, com o fundo na cor do texto.

## 1.0.0.42 — 15/12/2026
- **Pastas com projetos dentro abrem na árvore**: uma pasta sem tipo que tem outras pastas dentro (Tools, Testes64) ganha uma seta à esquerda do ícone e abre no lugar, como no Explorer. Clique na seta, ou use → para abrir e ← para fechar. O que está dentro é projeto como os outros: favorita, entra em grupo e abre o Claude. As pastas abertas continuam abertas ao reabrir o GTerm. O favorito de dentro de uma pasta só aparece no GTerm, não no cia do terminal.
- **Segundo terminal ao lado ou embaixo**: a bolinha no cabeçalho do segundo terminal troca o lado em que ele fica, e o vão entre ele e o terminal do projeto arrasta para mudar o tamanho de cada um. O lado e o tamanho valem para todos os projetos e ficam guardados.
- O Claude não espera mais o GTerm a cada ferramenta que usa: o aviso de que ele está trabalhando vai sem segurar o Claude. Ao abrir esta versão, os hooks do Claude Code são atualizados sozinhos.

## 1.0.0.41 — 14/12/2026
- O ícone do tipo também aparece na pasta de projeto que ganha o projeto com o Claude aberto nela (o Claude cria o .sln ou o .dproj na pasta vazia). Na 1.0.0.40 isso só valia com o projeto parado: com o Claude aberto, a pasta ficava com o ícone de pasta. Agora o tipo é conferido de novo sempre que você escolhe o projeto, aberto ou não.

## 1.0.0.40 — 08/12/2026
- Na árvore, a pasta de projeto criada vazia e que recebe o projeto depois (o .sln, o .dproj) passa a ganhar o ícone do tipo dela, como as outras. Antes ela ficava com o ícone de pasta até o GTerm ser reaberto. O tipo é conferido de novo quando você escolhe o projeto e quando a lista de projetos é relida.

## 1.0.0.39 — 08/12/2026
- **Horário limite**: em Configurações → Claude Code, escolha a hora de parar (17:45, por exemplo). O Claude aberto antes dela fica sabendo: antes de começar uma melhoria ou correção, ele estima se dá tempo e, se não der, faz até onde der, salva na memória o andamento (o que foi feito, o que falta e onde parou) e para. Quando o horário chega, o Claude que ainda estiver trabalhando é interrompido e recebe o pedido de salvar e parar. O que você mandar fazer depois do horário não é interrompido. Em branco, sem limite.

## 1.0.0.38 — 03/12/2026
- **Limite da sessão do plano**: quando a Sessão (5h) do plano chega a 86%, cada Claude que estiver trabalhando é interrompido e recebe o pedido de salvar na memória o andamento da tarefa (o que foi feito, o que falta e onde parou) e parar. Isso acontece uma vez por aba em cada janela de 5 horas: se você mandar continuar, ele não interrompe de novo. O Claude parado no prompt não é mexido, e o limite vale com o cartão Consumo aberto ou fechado.
- A engrenagem das Configurações às vezes não respondia ao clique: com o mouse parado em cima, a dica abria por cima do próprio botão e ficava com o clique. Agora a dica da engrenagem e a do convite de versão nova abrem acima do botão.
- Na árvore, a etiqueta com a contagem de cada grupo tem o mesmo tamanho com um algarismo ou com dois, e os nomes dos grupos começam todos no mesmo lugar.

## 1.0.0.37 — 02/12/2026
- **O cartão Consumo não fica mais parado depois de adiantar a data do Windows e voltar**: uma espera marcada com a data adiantada fazia o GTerm, o ctop e a dock esperarem até a data falsa chegar, sem atualizar os limites do plano. Agora espera de mais de duas horas é ignorada, porque nenhuma espera pedida de verdade passa disso, e uma leitura com data no futuro conta como velha.

## 1.0.0.36 — 19/11/2026
- **O ▶ abre no que falta no GNotas**: num projeto com item pendente na nota do caderno Projetos, o ▶ da árvore, o Enter, o duplo clique e o botão verde do quadro abrem o Claude direto na /gnotas. Sem nada pendente, abrem como sempre: retomam a sessão de hoje ou abrem na skill do projeto. O botão do quadro passa a dizer "Abrir nas Notas", e a sessão de hoje fica no Continuar a última. Para abrir sem as notas, use o Abrir o Claude do clique direito ou a Sessão nova.

## 1.0.0.35 — 19/11/2026
- **O que falta em cada projeto, pelo GNotas**: com uma nota do projeto no caderno Projetos do GNotas (Projetos\GTerm.md, por exemplo), o quadro do projeto parado diz quantos itens faltam e qual é o primeiro. A pílula Notas, no quadro, no cabeçalho do terminal e no clique direito da árvore, abre o Claude para fazê-los: ele marca ✅ no que ficou pronto e tira da galeria do GNotas as imagens dos itens feitos.
- **Configurações no jeito do GNotas**: a engrenagem no pé da árvore abre as seções à esquerda (Terminal, Avisos, Claude Code, GNotas e Sobre) e a escolhida à direita. A versão em uso, o procurar atualização e as notas da versão ficam no Sobre. Com versão nova, o convite verde aparece ao lado da engrenagem, e só então.
- Projetos e Sessões são duas pílulas do mesmo tamanho, de ponta a ponta da árvore, e o + das conversas foi para o lado da pesquisa.
- A pesquisa da árvore ficou mais compacta, com a lupa dentro, como a do GIsam.
- Na linha da árvore, a estrela e o ▶ são bolinhas do mesmo tamanho, com espaço entre elas: com o mouse em cima, o fundo da estrela encostava no ▶. O ▶ ficou no meio da bolinha.

## 1.0.0.34 — 17/11/2026
- Minimizar ou maximizar pelos botões do canto não tira mais o cursor do terminal: ao voltar a janela, dá para digitar direto, sem clicar no terminal antes.

## 1.0.0.33 — 17/11/2026
- **Ctrl+clique abre links e arquivos do terminal**: um endereço vai para o navegador, um arquivo abre no programa dele e uma pasta no Explorer, como as imagens de antes e depois que o Claude mostra, ou um `arquivo.cs:42`, que parte da pasta do projeto. Com o Ctrl apertado, o cursor vira a mãozinha em cima do que dá para abrir. Programas e scripts não rodam: o Explorer abre com eles marcados.
- **Arraste um arquivo para o terminal** e o caminho dele é colado, entre aspas se tiver espaço.
- **Ctrl+= e Ctrl+- aumentam e diminuem a fonte dos terminais**, como no Windows Terminal; Ctrl+0 volta ao tamanho padrão, e o Ctrl com a roda do mouse em cima do terminal também muda. O tamanho fica gravado, o mesmo das Preferências.
- Colar no terminal avisa o programa que o texto foi colado, como faz o Windows Terminal.

## 1.0.0.32 — 17/11/2026
- **Minimizar, maximizar e fechar ficaram como os do Windows**: ocupam a altura toda da faixa de cima, do topo até a borda da janela, e acendem nas cores do Windows 11, o fechar em vermelho até o canto. Antes ficavam menores, soltos no meio da faixa, o fechar acendia num vermelho claro solto da borda, e logo abaixo dele sobrava um pedaço que arrastava a janela em vez de fechar.
- Com a janela atrás de outra, os símbolos dos três botões se apagam, como nos outros programas.

## 1.0.0.31 — 16/11/2026
- A barra de título dos diálogos (confirmar, preferências…) fica da cor do diálogo, e não mais branca.

## 1.0.0.30 — 16/11/2026
- **As abas ficam na barra de título**: a faixa de cima do GTerm (Projetos e Sessões, as abas e as pílulas do canto) passou a ser a própria barra da janela, com minimizar, maximizar e fechar no canto direito. Para arrastar a janela, pegue em qualquer vão da faixa; o duplo clique ali maximiza.
- **Ctrl+← e Ctrl+→ andam pelas abas**, na ordem delas, e dão a volta, como o Ctrl+Tab, que continua valendo. São as teclas que pulam palavra no terminal: com uma aba só elas continuam fazendo isso, com Shift também, e dentro da pesquisa da árvore são do texto.
- O título da janela, com o aviso de qual projeto espera por você, agora aparece só na barra de tarefas e no Alt+Tab. A aba em amarelo e o botão piscando continuam avisando.
- O GTerm lê os arquivos do Claude sem impedir que ele grave neles ao mesmo tempo: um aviso de estado (terminou, espera por você) gravado bem nessa hora podia se perder.

## 1.0.0.28 — 13/11/2026
- **Visual novo**: a janela e a árvore ficam num plano mais escuro, e o terminal, o segundo terminal e o painel viram cartões de contorno fino em cima dele. No Windows 11 a barra de título pega a cor da janela.
- **O terminal ganhou moldura na cor do projeto**, a mesma da aba dele, e os botões da aba (Retomar, Sessão nova, Compactar, Code review…) passaram para o cabeçalho do cartão. Ali eles ficam quietos, só com o ícone na cor, e acendem com o mouse em cima; o Code review rodando continua aceso.
- **Consumo, ao lado do terminal**: a pílula Consumo, no canto, abre um cartão com o contexto da conversa, os limites do plano (a sessão de 5 horas e a semana, com a hora em que zeram), os tokens da sessão e o consumo do projeto nos últimos 14 dias. É o que o ctop mostrava no painel do cia, agora sem terminal e lendo só o que o Claude acrescentou à conversa. Com o projeto parado, mostra a última conversa dele.
- Quando os botões do cabeçalho não cabem (a janela estreita, o Consumo aberto), ficam só com o ícone, e a dica diz o que cada um faz. Antes, na janela estreita, um passava por baixo do outro.
- As abas viraram fichas de canto suave. Na árvore, a contagem de cada grupo fica numa etiqueta na cor dele, e o estado do Claude é um anel: vazado com ele parado, girando enquanto trabalha, cheio quando terminou ou espera por você.
- O segundo terminal mostra a pasta no cabeçalho do cartão dele.

## 1.0.0.27 — 12/11/2026
- **O Enter depois de sair do Claude volta à conversa que estava no terminal**: antes ele retomava a última conversa do projeto, que podia ser uma antiga e enorme se você tivesse aberto sem skill, ou retomado uma conversa pelas Sessões, e saído sem digitar nada. Agora volta à que estava ali, grande ou não. Se não havia nenhuma, abre como o botão Abrir o Claude.
- **O botão do projeto parado diz o que o clique vai fazer**: com o GTerm aberto de um dia para o outro, ele seguia mostrando "Retomar a sessão" e o clique abria uma sessão nova. O quadro agora relê a sessão a cada minuto: acompanha a virada do dia e a sessão que cresceu pelo cia no terminal.
- "Continuar a última sessão", no clique direito do projeto, só aparece quando há uma sessão que o Abrir o Claude não retoma, como o botão do quadro. Com o Claude aberto continua lá, como o Retomar da barra da aba.
- O Retomar da barra da aba, num projeto que ainda não tem conversa nenhuma, pergunta se abre "como o cia abriria", em vez de prometer continuar uma sessão que não existe.
- Uma sessão grande não é mais lida como vazia quando o Claude grava nela no instante da leitura, e o Retomar e o Enter abrem mais rápido: não medem mais o contexto quando não vão usá-lo.

## 1.0.0.26 — 09/11/2026
- **Sessão nova quando a última é grande ou de outro dia**: abrir o projeto só retoma a última sessão se ela for de hoje e tiver menos de 150 mil tokens de contexto, como o cia agora faz. Fora disso, o Claude abre numa sessão nova, na /delphi-writer ou no /retomar, e o quadro diz por quê. Sessões longas releem o contexto inteiro a cada pergunta e gastavam bem mais do limite do plano. A sessão antiga continua guardada: o botão Continuar a última, o Retomar da barra da aba e o Enter depois de sair do Claude abrem ela mesmo assim.
- O quadro do projeto mostra o contexto da sessão em tokens, no lugar do tamanho do arquivo.

## 1.0.0.25 — 04/11/2026
- **Abrir e retomar sem a janela travar**: ao retomar uma conversa longa, o Claude mostra a conversa inteira de novo, e o GTerm ficava parado até terminar de exibir tudo, sem atender clique nem teclado, com o cursor demorando a chegar na entrada do Claude. Agora o terminal exibe essa saída umas seis vezes mais rápido, a janela continua respondendo enquanto isso e o teclado já vai para o terminal logo ao abrir.
- Letras acentuadas e símbolos não viram mais "�" de vez em quando no meio da saída do Claude.
- Quando o Claude limpa e redesenha a tela, o histórico acima também é apagado, como no Windows Terminal. Antes a conversa podia aparecer repetida ao rolar para cima.

## 1.0.0.24 — 04/11/2026
- **Grupos em ordem alfabética**: os projetos dentro dos grupos, dos subgrupos e das pastas ficam sempre por nome, como no GRepos. Arrastar um projeto para um grupo, soltando no título ou em cima de outro projeto, leva-o para o lugar dele pelo nome. Antes ele ia para o fim do grupo ou para onde caía. Grupos que já estavam fora de ordem se arrumam sozinhos.
- Os Favoritos continuam na ordem que você escolhe, arrastando ou com Alt+↑/↓, porque são os números do cia.

## 1.0.0.23 — 04/11/2026
- **A barra lateral não rola mais sozinha ao soltar um projeto num subgrupo**: antes ela descia até o fim e voltava, e o subgrupo saía da vista. Agora fica onde estava, com o projeto à vista no grupo novo.
- O botão da versão, no rodapé, virou pílula como os outros, com o ícone de atualizar: azul no dia a dia e verde quando há versão nova. Um clique continua procurando e, havendo versão nova, já pergunta.

## 1.0.0.22 — 03/11/2026
- **Visual igual ao das outras ferramentas**: os botões seguem o mesmo padrão do GRepos, do GRemote, do GTest e do GConv, com pílulas, ícones e as mesmas cores para cada tipo de ação. O Abrir o Claude do projeto parado e o Retomar a conversa deixaram de ser o único botão cheio e viraram a pílula verde do Retomar, em negrito.
- Na barra lateral, o ▶ de cada linha virou uma bolinha verde, e a engrenagem das Preferências, uma bolinha azul. Painel e Terminal ficam acesos em azul enquanto estão abertos.
- Botão desligado fica cinza, como o Compactar com o Claude ocupado. Antes ele só ficava mais apagado e continuava parecendo clicável. O Code review rodando continua laranja, porque o texto dele mostra o andamento.
- Os botões das Preferências e das confirmações ganharam ícone e cor: Confirmar, Cancelar, Salvar, Notas da versão e o Instalar, Remover ou Corrigir de cada conta.
- **Arrastar os favoritos sem a lista piscar**: ao mudar a ordem dos Favoritos arrastando, a lista piscava a cada troca de lugar, e a linha arrastada podia voltar para onde estava e pular de novo, o que acontecia logo depois de marcar uma estrela ou quando o cia gravava um recente. Agora a linha acompanha o mouse sem piscar, e a ordem nova é gravada quando você solta.
- Na janela de grupo, a amostra de cor continua na cor dela com o mouse em cima. Antes ela ficava cinza.

## 1.0.0.21 — 30/10/2026
- **Menus com ícones**: o clique direito na barra lateral ganhou o visual do GRepos e do GRemote, com um ícone colorido em cada opção, nas mesmas cores dos botões. Em "Mover para", cada grupo aparece com a bolinha da cor dele.
- **Excluir conversa**: nas Sessões, o clique direito e o quadro da conversa agora têm "Excluir conversa…". Depois de confirmar, ela vai para a Lixeira do Windows, junto com o que o Claude guardava dela, e some da lista, do /resume e do cl. Conversa aberta só pode ser excluída depois de fechada.
- Excluir também tira a conversa das favoritas e dos grupos. Restaurada da Lixeira, ela volta para a lista, mas não para o grupo nem para as favoritas. Se o code review do projeto foi feito nela, a marca na barra lateral sai junto.

## 1.0.0.20 — 30/10/2026
- **Projetos que já passaram por code review**: na barra lateral aparece uma marca ao lado do nome, verde quando a revisão está em dia e amarela quando entrou commit depois dela. Passando o mouse aparece quando foi. Ao escolher o projeto, o quadro mostra quando foi a revisão, se ainda vale (`3 commits depois`, `2 arquivos alterados` ou `em dia`) e a primeira frase do resultado, em inglês, como o Claude escreve.
- Vale para o /code-review que roda em segundo plano, pedido pelo botão ou digitado no terminal. Só as revisões que terminaram contam, e projetos sem revisão registrada ficam sem marca.

## 1.0.0.18 — 30/10/2026
- **Code review com percentual**: a barra agora mostra quanto já andou, e o botão mostra, por exemplo, `Revisão ~45%`. Passando o mouse aparecem o tempo e os passos. O número é uma estimativa, feita pelo tempo que suas revisões anteriores levaram, e fica mais preciso conforme você usa: a revisão não informa em que fase está. Ele para em 99% e só chega a 100% quando ela termina de verdade.
- **Atualizar com um clique**: clicar na versão, no rodapé da barra lateral, procura e, havendo versão nova, já pergunta se pode atualizar. Antes eram dois cliques, e o segundo se perdia enquanto o primeiro procurava. Vale a partir da próxima atualização.
- O botão do rodapé ficou maior, e com versão nova vira uma pílula azul. Enquanto procura ou baixa, o andamento continua legível. Se algo falhar, a mensagem inteira aparece ao passar o mouse.

## 1.0.0.17 — 30/10/2026
- **Retomar ficou imediato**: o GTerm não manda mais o /compact sozinho ao retomar uma sessão. Passados os 300 KB, toda retomada compactava de novo e levava perto de um minuto para o Claude responder. O cia no terminal continua compactando como antes.
- **Compactar**: botão novo na barra da aba, para resumir a conversa quando você quiser. Fica disponível com o Claude parado, esperando um pedido, e esmaecido enquanto ele trabalha ou ainda está abrindo. Precisa dos avisos do Claude Code instalados em Preferências.
- **Code review**: botão novo na barra da aba, que manda o /code-review ao Claude. Ao lado dele, uma barra em linha mostra a revisão, também quando você digita o comando no terminal: azul e em movimento enquanto trabalha, com o tempo no botão, verde ao terminar e vermelha se for interrompida. A revisão não informa em que fase está, então a barra não mostra percentual. Passando o mouse aparecem os passos. Depois de 30 minutos do fim ela some.
- Abrir ou retomar o Claude já deixa o teclado no terminal: dá para digitar sem clicar nele antes.
- Encerrar a aba da frente traz a próxima, com o teclado no terminal. Se ela era a última da fila, vem a anterior.

## 1.0.0.16 — 30/10/2026
- O grupo **Favoritos** só aparece quando há algum favorito: marcar a estrela do primeiro projeto faz o grupo surgir, e tirar a do último faz ele sumir.
- **Escolher os grupos da barra lateral**: clique direito no título de um grupo e use "Ocultar este grupo", ou marque e desmarque em "Grupos à vista". Vale para qualquer grupo, como Recentes, Ocultos, DBISAM ou os dias das Sessões, e também para os que você criou. O grupo sai com o que está dentro, e a pesquisa continua achando. Para trazer de volta, use "Grupos à vista" no clique direito em outro título ou no fundo da lista.

## 1.0.0.15 — 30/10/2026
- **Grupos e subgrupos** na barra lateral, como no GRepos: o botão de pasta ao lado da pesquisa cria um grupo, e o clique direito num grupo cria um subgrupo, edita o nome, a cor e onde ele fica, ou exclui. Excluir não apaga nada: o que estava dentro sobe um nível. DBISAM e Private também recebem subgrupos e podem mudar de cor.
- **Arrastar**: leve um projeto para um grupo, ou para o meio de outros, e a ordem fica gravada. Um traço mostra onde ele vai cair. Arrastar para a pasta dele o devolve, e arrastar para Favoritos favorita. Um grupo arrastado para outro vira subgrupo. O clique direito tem o mesmo caminho em "Mover para".
- **Ocultar**: o clique direito tira da barra lateral o projeto que você não usa. Ele fica no grupo Ocultos, no fim da lista, e a pesquisa continua achando. Mostrar de novo devolve ao lugar em que estava.
- **Sessões** ganhou o mesmo: grupos e subgrupos de conversas, arrastar e ocultar. A conversa num grupo sai do dia dela, e os grupos das conversas são separados dos grupos dos projetos.
- **Paleta de cores** do GRepos, com 63 cores, nos grupos e no botão Cor da barra das abas.
- O GTerm abre em menos da metade do tempo, e abrir um grupo grande também ficou mais rápido. A primeira abertura depois de atualizar continua mais demorada. A lista de Sessões já vem lida quando você clica nela. O arquivo da atualização ficou cerca de um terço maior.

## 1.0.0.14 — 29/10/2026
- Ao passar de Projetos para Sessões, a primeira favorita já aparece escolhida, com o quadro dela. Sem favoritas, aparece a primeira conversa da lista. Voltar para Projetos traz o projeto que estava à vista.
- Todos os favoritos são numerados, como no cia: a numeração não para mais no 9. O Ctrl+1 a Ctrl+9 continua levando aos nove primeiros.

## 1.0.0.13 — 29/10/2026
- Projetos, Sessões e o + ganharam cor: laranja, roxo e azul. A pílula do modo em uso fica inteira na cor; a outra fica só com o ícone colorido e acende com o mouse em cima.
- Os botões ficaram todos do mesmo tamanho. A barra embaixo das abas agora tem as mesmas pílulas da tela de abrir o Claude, com as mesmas cores e ícones: Retomar em verde e Encerrar o Claude em vermelho. Ela tem a altura da pesquisa ao lado.
- O + ficou redondo, e o botão de retomar a sessão ou a conversa virou uma pílula, como os outros.

## 1.0.0.12 — 28/10/2026
- **Sessões**: o cl agora está no GTerm. Na pílula Sessões, em cima da barra lateral, aparecem as conversas do Claude de todas as pastas: as favoritas em cima e as outras por dia (Hoje, Ontem, Esta semana, Mais antigas). A pesquisa procura pelo título ou pelo projeto.
- Clique numa conversa para ver o branch, quando foi, o tamanho e se está aberta. Retomar (▶, Enter ou duplo clique) abre a conversa na aba do projeto dela, como o cl com o número. Se ela já está numa aba, o GTerm só vai para a aba. Se está aberta em outro terminal, ele pergunta antes.
- A estrela favorita a conversa. As favoritas são as mesmas do cl: favoritar num lado aparece no outro.
- O + ao lado das pílulas abre o Claude sem nenhuma conversa, na sua pasta pessoal, numa aba Claude.
- Escolher um projeto com uma sessão muito grande ficou bem mais rápido: o GTerm lê só o fim do arquivo para saber o que vai retomar.

## 1.0.0.11 — 28/10/2026
- A pesquisa de projetos começa na mesma altura do quadro do terminal, e a barra lateral e o terminal não descem mais quando a primeira aba abre.
- A engrenagem das Preferências foi para o rodapé da barra lateral, ao lado da versão, no azul do ícone do GTerm. A pesquisa ficou com a largura toda.
- Na tela de abrir o Claude, Sessão nova, Pedido…, Pull request e Sem skill viraram pílulas coloridas, cada uma com ícone e cor própria, como no GTest.

## 1.0.0.10 — 28/10/2026
- A estrela dos favoritos fica sempre à vista na barra lateral, cheia e amarela, em qualquer grupo. Nos outros projetos, a estrela vazada continua aparecendo só com o mouse em cima.
- **Mudar a ordem dos favoritos**: arraste o projeto para cima ou para baixo dentro de Favoritos. A ordem nova vale para o Ctrl+1 a Ctrl+9 e para os números do cia. Com o projeto escolhido na barra lateral, Alt+↑ e Alt+↓ fazem o mesmo.
- **Quadro do projeto**: ao escolher um projeto ainda sem o Claude aberto, aparece o mesmo resumo do dashboard do cia: o branch, se há arquivos alterados ou commits a mandar e receber, o último commit, se tem CLAUDE.md, a sessão que vai ser retomada (quando, tamanho e assunto) e a última vez que o projeto foi aberto, com o pedido.

## 1.0.0.9 — 28/10/2026
- **Favoritar pela barra lateral**: passe o mouse sobre um projeto e clique na estrela para pôr nos Favoritos ou tirar de lá, sem abrir o menu. A estrela fica cheia e amarela nos favoritos, em qualquer grupo onde o projeto aparecer.
- O botão do segundo terminal, no canto superior direito, virou uma pílula "Terminal" no estilo das abas. Fica acesa enquanto o segundo terminal está aberto. O botão do painel lateral ficou igual.

## 1.0.0.8 — 28/10/2026
- **O GTerm virou o cia com tela**: a barra lateral é a lista do dashboard do cia, com Favoritos, Recentes e uma pasta por base (DBISAM e Private). Os projetos são as pastas das bases, sem cadastro. Favoritar aqui aparece no cia e vice-versa, e o que o cia abre no Windows Terminal entra nos Recentes sem reabrir o GTerm.
- O Claude abre direto no terminal do projeto, como o cia faria: retoma a última sessão com conversa (com /compact quando ela passa de 300 KB) ou, sem sessão, abre na /delphi-writer (DBISAM) ou no /retomar (Private). O projeto parado mostra o que vai acontecer, e os botões Sessão nova, Pedido…, Pull request e Sem skill.
- Os projetos abertos viram **abas** em cima do terminal, cada uma na cor do projeto, a mesma do GTest. **Ctrl+Tab** passa por elas, e **Ctrl+1** a **Ctrl+9** vão aos favoritos, como os números do cia.
- Embaixo das abas, uma barra com os botões do projeto da frente: Retomar, Sessão nova, Pedido…, Pull request, Sem skill, Cor e Encerrar o Claude. Trocar de aba troca os botões.
- Encerrar o Claude, ou abrir de novo de outro jeito, manda o **/exit** antes, como você faria no terminal. Se ele não sair em alguns segundos, é encerrado à força. A confirmação continua.
- Depois de sair do Claude, Enter no terminal abre de novo retomando a sessão.
- O cursor é sempre a barra, também dentro do Claude, que antes desenhava um bloco.
- Por enquanto todos os projetos abrem na conta padrão do Claude: os grupos e as cores por conta saíram, e o projeto da outra conta (cim) fica para uma próxima versão.

## 1.0.0.7 — 07/10/2026
- **Aviso de atenção**: quando um projeto que não está à vista termina ou para para perguntar algo, o nome dele fica em destaque na barra lateral, o título da janela diz quem espera por você e, com o GTerm atrás de outra janela, o botão dele pisca na barra de tarefas. Dá para desligar em Preferências.
- **Segundo terminal**: o botão novo no canto superior direito abre um shell simples embaixo do terminal do projeto, na mesma pasta, para rodar um build ou um git sem interromper o Claude. Ele é encerrado junto com o terminal do projeto.
- Atalhos: **Ctrl+1** a **Ctrl+9** vão direto ao projeto naquela posição, e **Ctrl+Shift+P** procura o projeto pelo nome.
- Clique direito no título de uma conta: iniciar todos os projetos dela ou encerrar todos os terminais (com confirmação). No menu do projeto, "Mover para cima" e "Mover para baixo" mudam a ordem da lista.
- Avisos do Claude Code: se o GTerm mudou de pasta, os avisos instalados passam a apontar para o lugar novo sozinhos ao abrir. Em Preferências, a conta nessa situação mostra o botão "Corrigir".
- Procurar atualização deixou de falhar quando o GitHub recusa a consulta por excesso de pedidos.
- Projeto aberto com `cim` sem conta informada aparece no grupo da outra conta, quando há só uma além da padrão.

## 1.0.0.6 — 07/10/2026
- Cor por conta do Claude: o título do grupo, o plano e os projetos da conta aparecem na mesma cor, e a pílula com o nome acima do terminal acompanha. A cor de cada conta é escolhida em Preferências, no círculo ao lado dela.
- A cor deixou de ser escolhida projeto a projeto: o campo saiu da tela de editar projeto.

## 1.0.0.5 — 07/10/2026
- Cores no terminal: quando o aplicativo era aberto de dentro de um terminal com o Claude Code, o prompt (oh-my-posh), os scripts de abertura e o próprio Claude saíam sem cor, e isso continuava depois de uma atualização automática. Agora os terminais nascem com as cores normais em qualquer caso. Vale a partir da próxima abertura: se ainda estiver sem cor logo depois de atualizar, feche e abra o aplicativo uma vez.

## 1.0.0.4 — 07/10/2026
- Sem mudanças no aplicativo: versão publicada para conferir a atualização automática corrigida na 1.0.0.3.

## 1.0.0.3 — 07/10/2026
- Atualização: depois de baixar, o aplicativo abre a versão nova e fecha a antiga sozinho. Antes ficava parado em "Baixando… 100%" e era preciso fechar e abrir à mão. Vale a partir da próxima atualização.

## 1.0.0.2 — 07/10/2026
- Barra lateral: o grupo de cada conta do Claude mostra o nome de quem está logado (o e-mail fica na dica) e o plano em destaque. Clicar no título recolhe ou abre os projetos da conta, e a escolha fica guardada.
- Preferências: cada conta aparece com nome, e-mail e plano, além da pasta.
- Rodapé: depois de procurar atualização, um ✓ ao lado da versão diz que você já está na mais recente, no lugar da frase que saía cortada.

## 1.0.0.1 — 07/10/2026
- Primeira versão publicada: vários terminais numa janela só, um por projeto, na barra lateral em vez de abas. Encerrar um terminal, remover um projeto ou fechar a janela com algo rodando sempre pede confirmação.
- Nada roda sozinho ao abrir o aplicativo: cada projeto fica parado até você clicar no **▶** da linha dele.
- Cada projeto tem cor, shell (PowerShell, Prompt de Comando ou Git Bash) e um **comando ao abrir**, digitado sozinho assim que o terminal sobe.
- O ponto ao lado do projeto mostra o estado do terminal: amarelo rodando, piscando quando espera por você, verde quando terminou bem e vermelho quando terminou com erro.
- **Claude Code**: com os avisos instalados em Preferências, o estado passa a ser o que o próprio Claude informa. O menu do projeto abre o Claude em sessão nova, sem skill, num pedido do Mantis ou em pull request, e cada projeto pode usar outra conta.
- Com mais de uma conta do Claude, a barra lateral junta os projetos por conta, com o e-mail e o plano de cada uma.
- **Painel lateral** opcional por projeto, para acompanhar o consumo do Claude ao lado do terminal.
- Preferências: fonte e tamanho do terminal. A fonte padrão é uma Nerd Font, para os ícones do prompt aparecerem.
- O aplicativo procura versão nova uma vez por dia e se atualiza sozinho pelo rodapé da barra lateral.