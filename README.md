# windows-ilhas

Uma cara nova para o Windows 11: ilhas translúcidas no topo da tela e uma busca que abre com **a tecla Windows**.

Não substitui nenhuma parte do Windows. A barra original continua lá, só se esconde sozinha: encoste o mouse embaixo para vê-la.

## Instalar

```
git clone https://github.com/saantanavitor/windows-ilhas
cd windows-ilhas
instalar.cmd
```

Sem Git: **Code → Download ZIP**, extraia e abra `instalar.cmd`. São dois pedidos de administrador: um instala o [YASB](https://github.com/amnweb/yasb) pelo winget, o outro troca a tecla. **Reinicie no fim** para a tecla valer.

Para atualizar, `git pull` e `instalar.cmd` de novo. `desinstalar.cmd` desfaz tudo.

## A tecla Windows

A troca usa o *Scancode Map*, um recurso do próprio Windows. Nenhum programa fica aberto por causa dela.

| Tecla | Passa a ser |
|---|---|
| Windows (esquerda) | busca |
| Menu (ao lado do Ctrl direito) | tecla Windows: Menu + E, Menu + V, Menu + L... |

Se o teclado não tem a tecla Menu, os atalhos com Windows deixam de existir. Para manter a tecla como era, use `instalar.cmd sem-tecla`: a busca abre pela lupa. Para desfazer só a troca, `windows\tecla-windows.cmd normal` e reinicie.

## Usar

| | |
|---|---|
| clique no relógio | calendário com feriados |
| clique em CPU ou memória | gráfico |
| clique no volume | saída de som e volume por app |
| botão direito no volume | mudo |
| setinha da bandeja | programas em segundo plano |
| Alt + clique num ícone da bandeja | fixa o ícone na barra, ou solta |

Na busca: `=` conta, `/` arquivo, `@` configuração do Windows, `>` comando do sistema, `?` pesquisa no Google.

## Mudar

- Cores e transparência: primeiras linhas de `yasb/styles.css`
- Blocos e ordem: `widgets` em `yasb/config.yaml`

A bateria só aparece em notebook.

## Licença

MIT. Os estilos partem dos padrões do YASB (MIT, © 2024 AmN).
