# Arquipélago

Visual clean para Windows 11: ilhas de vidro no lugar da barra de tarefas e uma busca que abre com **a tecla Windows**.

É um programa só, escrito do zero em C#. Não injeta nada no Windows nem em outros programas: a barra original só fica escondida enquanto ele está aberto, e volta quando ele fecha.

## Instalar

```
git clone https://github.com/saantanavitor/arquipelago
cd arquipelago
instalar.cmd
```

Sem Git: **Code → Download ZIP**, extraia e abra `instalar.cmd`.

O instalador monta o programa no seu PC. Se faltar o .NET SDK da Microsoft, ele instala pelo winget. São até dois pedidos de administrador: um para o .NET, outro para a tecla. **Reinicie no fim** para a tecla valer.

O programa fica em `%USERPROFILE%\.config\arquipelago`, abre assim que você entra no Windows (por uma tarefa do Agendador, sem esperar a fila dos outros programas) e não depende mais da pasta baixada. Para atualizar, `git pull` e `instalar.cmd` de novo. `desinstalar.cmd` desfaz tudo.

## A tecla Windows

A troca usa o *Scancode Map*, um recurso do próprio Windows.

| Tecla | Passa a ser |
|---|---|
| Windows (esquerda) | busca |
| Menu (ao lado do Ctrl direito) | tecla Windows: Menu + E, Menu + V, Menu + L... |

**Muitos notebooks não têm a tecla Menu.** Neles, os atalhos com Windows deixariam de existir. Para manter a tecla como era, use `instalar.cmd sem-tecla`: a busca abre com **Alt + Espaço**. Para desfazer só a troca, `windows\tecla-windows.cmd normal` e reinicie.

## Usar

**Apps, no meio**

| | |
|---|---|
| clique | abre, mostra ou minimiza |
| pontinhos embaixo do ícone | janelas abertas (até quatro) |
| parar o mouse no ícone | prévia das janelas |
| botão direito num app | manter na barra, nova janela, fechar |
| botão direito no botão roxo | buscar, mostrar a barra do Windows, abrir com o Windows, fechar |

**À direita: programas em segundo plano, som e relógio**

| | |
|---|---|
| clique na data | calendário com feriados nacionais |
| clique no som | música, volume, saída de som e energia |
| rodinha / botão direito no som | volume / mudo |
| Alt + clique num ícone | guarda o ícone no painel do som, ou traz de volta |
| Ctrl + clique num ícone | passa o ícone para a ilha do relógio, ou de volta |

As janelas maximizadas terminam em cima das ilhas, e o fundo atrás delas escurece. Em tela cheia, tudo some.

**Busca:** apps, arquivos, configurações, contas e comandos como desligar. Só a opção "Pesquisar no Google" usa a internet, e só se você escolher.

A bateria só aparece em notebook.

## Painel lateral

Na busca, digite "painel" e escolha **Painel lateral ou barra**. A barra do monitor principal fica só com os apps, e o resto vai para um painel na lateral da tela mais larga: relógio, saídas de som, volume por programa, música e ícones da bandeja.

Quando um jogo abre, o painel entra sozinho no **modo Jogo**: mostra os seus outros jogos e os apps abertos. O volume fica em ícones, o geral e o de cada programa com som: a rodinha do mouse muda, o clique silencia. Se o jogo abrir na tela do painel, ele vai para a outra. O programa só vê qual executável está aberto; não toca no jogo.

No **modo Trabalho**, cada projeto tem um botão para o Claude e outro para o DeepSeek, que abrem já na pasta dele. O Claude abre pelo link do próprio app. O DeepSeek Harness não aceita pasta no link, então abre pela interface local dele (`dsh web`), só neste PC; ela fecha com o Arquipélago ou depois de meia hora sem janela. Use o painel ou o app do DeepSeek, um de cada vez: juntos, um apaga a lista de projetos do outro. Na primeira vez entram as pastas de Documentos que têm `.git`, `CLAUDE.md` ou `AGENTS.md`. A lista fica em `projetos.json`.

Se o programa cair ou for encerrado à força, um vigia (`ArquipelagoVigia.exe`) abre de novo em poucos segundos; se cair várias vezes seguidas, a barra do Windows volta. Para fechar de verdade, use a opção de sair do menu.

O cartão da música mostra a capa que o próprio player entrega ao Windows; nada é buscado na internet.

Logo abaixo ficam os **apps abertos**: um clique traz o programa para a frente, mesmo com o jogo aberto. Com mais de uma janela, você escolhe qual; o botão direito fecha.

Na lista de jogos, **adicionar** põe um jogo que o programa não reconheceu e traz de volta os que você tirou. Para tirar um, clique nele com o botão direito.

Os três últimos itens copiados aparecem nas três abas; um clique copia de novo. As senhas marcadas por gerenciadores não entram.

## Teclado só em ABNT2 (opcional)

`windows\teclado-abnt2.cmd` tira os outros teclados da sua conta e da tela de entrada, para o Windows não trocar sozinho para o internacional. Se algum programa devolver outro teclado, o Arquipélago o tira de novo.

## Ferramentas

| Atalho | |
|---|---|
| Ctrl + Alt + V | **Copiados:** os últimos textos e imagens que você copiou, e textos prontos fixados |
| Ctrl + Alt + T | **Texto da tela:** selecione um pedaço da tela e o texto vai para a área de transferência |
| Ctrl + Alt + ← ou → | janela na metade esquerda ou direita |
| Ctrl + Alt + ↑ | maximizar ou voltar |
| Ctrl + Alt + Shift + ← ou → | janela para a outra tela |

Sem atalho:

- **Prateleira:** solte arquivos nas ilhas para guardá-los por um instante e arraste para onde quiser.
- **Volume por programa:** também no painel do som.
- **Terços de tela:** pela busca, digite "terço".

A busca abre quase todas pelo nome: digite "copiados", por exemplo. Se um atalho já for de outro programa, ele continua com o outro.

**Senhas:** Copiados ignora o que os gerenciadores de senha marcam como secreto, como faz o KeePassXC. Uma senha copiada de um programa que não faz essa marca pode entrar na lista; para esses casos, há o botão de pausar. O histórico fica só na memória e some ao fechar o programa. Os textos fixados ficam no disco sem criptografia, então não fixe senhas.

Tudo roda no seu PC, inclusive a leitura do texto da tela.

## Se algo travar

```
%USERPROFILE%\.config\arquipelago\app\Arquipelago.exe --fechar
```

Fecha o programa e devolve a barra do Windows.

## Licença

MIT
