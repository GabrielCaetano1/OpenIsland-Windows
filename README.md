<div align="center">

# OpenIsland

Uma pílula preta no topo da tela do Windows que mostra os seus agentes do Claude Code e a música que está tocando.

<sub>Windows 10 e 11 · C# e Direct3D · licença MIT</sub>

<img src="docs/media/slim-team.png" alt="O painel dos agentes: quatro bonecos coloridos, um para cada sessão do Claude Code, com o nome do projeto embaixo" width="640">

<sub>As imagens desta página são do próprio app, no modo de demonstração.</sub>

</div>

## O que é

O OpenIsland fica no topo da tela e reúne o que você consulta o dia todo enquanto trabalha com o Claude Code: quais agentes estão rodando, qual está esperando você, a música que está tocando, seus projetos e os servidores locais. Quando você não precisa dele, ele recolhe e vira uma linha fina.

A animação de abertura toca só na primeira vez que o app roda e na primeira vez depois de cada atualização.

## O que tem

| Página | O que mostra |
|---|---|
| **Agentes** | Cada sessão do Claude Code neste PC, o que ela está fazendo e se está esperando você. Conversas do OpenCode, do Copilot e do Antigravity aparecem junto. |
| **Música** | O que está tocando no Spotify, no navegador ou em outro player: capa, tempo, voltar, pausar e avançar. |
| **Uso** | Uso do Claude Code calculado no seu PC. Os limites do plano só são consultados quando você clica. |
| **Projetos** | Pastas em que você usou o Claude Code, para abrir no Explorer ou no editor. |
| **Servidores** | Servidores rodando em localhost e qual sessão abriu cada um. Parar um deles pede um segundo clique. |
| **Bolso** | Arquivos soltos em cima da pílula, guardados para depois. |
| **Ajustes** (engrenagem) | Quando o app abre, como ele se comporta, avisos, idioma, monitor, cores e tamanho da pílula. |

Quando um agente termina, o Bloub, o mascote, sai da pílula e avisa ao lado do cursor. Quando um agente precisa de você, a pílula fica laranja e não recolhe até você responder. O botão direito nela é um "agora não": ela recolhe, e a linha continua laranja.

O app está em português e em inglês. Ele segue o idioma do Windows, e você pode escolher outro nos ajustes.

<table>
  <tr>
    <td width="50%"><img src="docs/media/slim-agents.png" alt="Página Agentes com quatro sessões e o que cada uma está fazendo"></td>
    <td width="50%"><img src="docs/media/slim-servers.png" alt="Página Servidores com os servidores agrupados pela sessão que os abriu"></td>
  </tr>
</table>

### Como usar

- **Passe o mouse na pílula** para abrir os agentes. Em cima da capa do álbum, abre a música.
- **Os botões no canto do painel** levam à lista de agentes e ao Uso. As outras páginas ficam nas abas.
- **Clique no avatar de um agente** para ir à conversa dele: no aplicativo do Claude, ou na janela do terminal.
- **A caixa de mensagem** faz uma pergunta a uma cópia da conversa. Ela responde, mas não altera arquivos.
- **O ícone da bandeja** tem Agentes, Uso e limites, Ajustes, iniciar com o Windows e sair.
- Com uma janela embaixo dela, a pílula recolhe e vira uma linha fina. Encoste na linha para ela voltar.

### Ajustes

<img src="docs/media/slim-settings.png" alt="Página de ajustes, na parte Geral: abertura, comportamento, idioma e monitor" width="640">

- **Abertura:** manual, junto com o Windows, ou junto com o Claude. Nesse último caso o app inicia escondido com o Windows, aparece quando o Claude abre e some quando ele é encerrado.
- **Avisos:** voo do Bloub ao terminar, aviso que fica até você responder e som. O som toca quando um agente termina ou precisa de você, e vem desligado.
- **Outros agentes:** mostra as conversas do OpenCode, do Copilot e do Antigravity (veja abaixo). Vem ligado.
- **Aprovar pela ilha:** mostra na ilha os pedidos de permissão, as perguntas e os planos das suas conversas, para responder ali mesmo (veja abaixo). Vem desligado.
- **Comportamento:** abrir ao passar o mouse ou só no clique, tempo de espera, recolher sobre janelas, música na pílula e prioridade para a música, que faz a pílula abrir na página Música enquanto o Spotify ou o YouTube toca. O Windows não informa o site, então qualquer áudio do navegador conta.
- **Idioma e monitor:** português ou inglês, e em qual tela a ilha fica. Se a tela escolhida for desligada, a ilha vai para a principal e volta quando ela for ligada de novo.
- **Aparência:** cor de destaque, tom do fundo e tamanho da pílula.

As escolhas ficam em `%APPDATA%\Island\preferences.json`.

### Aprovar pela ilha

Ao ligar **Aprovar pela ilha**, o app acrescenta um gancho (`PermissionRequest`) em `~/.claude/settings.json` e guarda ao lado uma cópia do arquivo como estava. Ao desligar, ou ao fechar a ilha, tira o gancho e a cópia.

- O pedido aparece na ilha e no Claude ao mesmo tempo. Vale a primeira resposta, e o outro lado some.
- A ilha nunca responde sozinha. Ao fechar, ela tira o gancho, e o Claude pergunta como sempre. Se ela cair, o gancho fica até a próxima abertura, que o troca por outro.
- O pedido aparece inteiro, inclusive o que muda num arquivo. Se for longo, o botão de permitir só surge depois de rolar até o fim.
- O gancho só fala com este computador, com uma chave criada na hora.

### Outros agentes

As conversas do OpenCode, do Copilot e do Antigravity aparecem ao lado das do Claude Code, enquanto esses programas estão abertos. Dá para acompanhar e ir até a janela deles. Responder e aprovar continuam sendo feitos lá.

| Programa | O que aparece |
|---|---|
| **OpenCode** | Se está trabalhando, cada etapa, as mensagens e a lista de tarefas. |
| **Copilot** (no terminal) | Se está trabalhando, cada etapa, as mensagens e quando espera você, com o que ele pede. |
| **Antigravity** | O título da conversa e se está trabalhando, parado ou esperando você. |

A ilha mostra no máximo seis agentes, e os do Claude Code têm prioridade.

## Decisões do projeto

- **Música sem login.** Ela vem dos controles de mídia do Windows, sem conta e sem internet.
- **Nada gasta sua cota sozinho.** Os limites do Claude só são consultados quando você clica.
- **Sem atalhos globais.** `Ctrl+Alt` é o `AltGr` do teclado ABNT2, e um atalho desses atrapalharia a digitação.
- **Poucas páginas.** Só entra o que é usado no dia a dia.

## Instalar

1. Baixe o **`OpenIsland-win-Setup.exe`** na [última versão](https://github.com/GabrielCaetano1/OpenIsland-Windows/releases/latest).
2. Abra o arquivo. Ele instala só para o seu usuário, sem pedir administrador e sem precisar do .NET.

O instalador não tem assinatura digital, então o Windows pode mostrar o aviso "O Windows protegeu o computador". Para continuar, clique em **Mais informações** e em **Executar assim mesmo**.

O app instalado se atualiza sozinho: ele baixa a versão nova em segundo plano e a instala quando a ilha fecha. Para remover, use **Aplicativos instalados** no Windows.

Precisa do Windows de 64 bits. Se preferir não instalar, baixe o `OpenIsland-win-Portable.zip`, extraia e abra o `OpenIsland.exe`.

### Compilar do código

Com o [SDK do .NET 10](https://dotnet.microsoft.com/download):

```powershell
git clone https://github.com/GabrielCaetano1/OpenIsland-Windows.git
cd OpenIsland-Windows
dotnet publish src/Island.Lab -c Release -o app
.\app\IslandLab.exe
```

Para ver com dados de exemplo, sem ler suas sessões do Claude:

```powershell
.\app\IslandLab.exe --showcase
```

## Como funciona

O app não usa WPF, WinForms nem Electron. Ele desenha direto na placa de vídeo.

| Parte | Tecnologia |
|---|---|
| Linguagem | C# com .NET 10 |
| Desenho | Direct2D e Direct3D 11, pela biblioteca [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows) |
| Janela transparente | Win32 e DirectComposition |
| Música | Controles de mídia do Windows (`GlobalSystemMediaTransportControls`), chamados por COM |
| Agentes e uso | Leitura de `~/.claude/sessions` e `~/.claude/projects` |
| OpenCode e Antigravity | Leitura dos bancos SQLite deles, com o `winsqlite3.dll` do Windows |
| Copilot | Leitura das conversas em `~/.copilot/session-state` |

O código fica em `src/Island.Lab`. As pastas `design/` e `docs/` são estudos de tela e notas, e não fazem parte do app.

## Privacidade

- Não há conta, telemetria nem servidor próprio.
- O app lê os arquivos do Claude Code e não escreve neles. A única exceção é o gancho de **Aprovar pela ilha**, que vem desligado e só fica no `settings.json` enquanto a ilha está aberta.
- Do OpenCode, do Copilot e do Antigravity, o app só lê os registros das conversas, abertos em modo somente leitura. Ele não toca nos arquivos de login deles.
- Clicar no cartão de limites, ou enviar uma pergunta a um agente pela ilha, usa a sua cota do Claude Code.

## Referências

| Projeto | Papel aqui | Licença |
|---|---|---|
| [jeremy-prt/bloub](https://github.com/jeremy-prt/bloub) | **Mascote.** O motor do Bloub, portado para C#. | MIT |
| [Ebullioscopic/Atoll](https://github.com/Ebullioscopic/Atoll) | **Referência de ideias**, no macOS. | GPL-3.0 |
| [FlorianButz/DynamicWin](https://github.com/FlorianButz/DynamicWin) | **Referência de ideias**, no Windows. | CC BY-SA 4.0 |

Nenhum código do Atoll ou do DynamicWin foi copiado. As licenças dos dois são diferentes da MIT deste projeto e exigem que versões derivadas mantenham a mesma licença. Por isso, só ideias vêm de lá, nunca trechos de código.

Este projeto não é afiliado à Apple, à Anthropic nem ao Spotify.

## Licença

[MIT](LICENSE). O OpenIsland foi construído a partir do código do [Island](https://github.com/UsoguiH/dynamic-island-windows), © 2026 UsoguiH, publicado sob a mesma licença. Os avisos dos componentes de terceiros estão em [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
