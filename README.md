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

O programa fica em `%USERPROFILE%\.config\arquipelago`, abre com o Windows e não depende mais da pasta baixada. Para atualizar, `git pull` e `instalar.cmd` de novo. `desinstalar.cmd` desfaz tudo.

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

## Ferramentas

| Atalho | |
|---|---|
| Ctrl + Alt + V | **Copiados:** os últimos textos e imagens que você copiou, e textos prontos fixados |
| Ctrl + Alt + T | **Texto da tela:** selecione um pedaço da tela e o texto vai para a área de transferência |
| Ctrl + Alt + P | **Espiar:** mostra o arquivo selecionado no Explorador sem abrir o programa dele |
| Ctrl + Alt + ← ou → | janela na metade esquerda ou direita |
| Ctrl + Alt + ↑ | maximizar ou voltar |
| Ctrl + Alt + Shift + ← ou → | janela para a outra tela |

Sem atalho:

- **Prateleira:** solte arquivos nas ilhas para guardá-los por um instante e arraste para onde quiser.
- **Não dormir:** no painel do som, impede o PC e a tela de dormirem até você desligar.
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
