<div align="center">

# AgentIsland

Uma pílula preta no topo da tela do Windows que mostra os seus agentes do Claude Code e a música que está tocando.

<sub>Baseado em <a href="https://github.com/UsoguiH/dynamic-island-windows">UsoguiH/dynamic-island-windows</a> · Windows 10 e 11 · C# e Direct3D · licença MIT</sub>

<img src="docs/media/slim-team.png" alt="O painel dos agentes: quatro bonecos coloridos, um para cada sessão do Claude Code, com o nome do projeto embaixo" width="640">

<sub>As imagens desta página são do próprio app, no modo de demonstração.</sub>

</div>

## O que é

O AgentIsland parte do código do [Island, de UsoguiH](https://github.com/UsoguiH/dynamic-island-windows), que faz muita coisa: 17 abas, abas criadas por descrição, formulário para lançar agentes, atalhos globais. Esta versão fica só com o que é usado no dia a dia, corrige alguns incômodos e liga a música no que está tocando de verdade.

## O que tem

| Página | O que mostra |
|---|---|
| **Agents** | Cada sessão do Claude Code neste PC, o que ela está fazendo e se está esperando você. |
| **Music** | O que está tocando no Spotify, no navegador ou em outro player: capa, tempo, voltar, pausar e avançar. |
| **Usage** | Uso do Claude Code calculado no seu PC. Os limites do plano só são consultados quando você clica. |
| **Projects** | Pastas em que você usou o Claude Code, para abrir no Explorer ou no editor. |
| **Servers** | Servidores rodando em localhost e qual sessão abriu cada um. Parar um deles pede um segundo clique. |
| **Pocket** | Arquivos soltos em cima da pílula, guardados para depois. |

Quando um agente termina, o Bloub, o mascote, sai da pílula e avisa ao lado do cursor.

<table>
  <tr>
    <td width="50%"><img src="docs/media/slim-agents.png" alt="Página Agents com quatro sessões e o que cada uma está fazendo"></td>
    <td width="50%"><img src="docs/media/slim-servers.png" alt="Página Servers com os servidores agrupados pela sessão que os abriu"></td>
  </tr>
</table>

### Como usar

- **Passe o mouse na pílula** para abrir os agentes. Em cima da capa do álbum, abre a música.
- **Os botões no canto do painel** levam à lista de agentes e ao Usage. As outras páginas ficam nas abas.
- **O ícone da bandeja** tem Agents, Usage, iniciar com o Windows e sair.
- Com uma janela embaixo dela, a pílula recolhe e vira uma linha fina. Encoste na linha para ela voltar.

## O que mudou em relação ao original

- **Música de verdade.** No original, a tela era uma amostra com canções fixas. Aqui ela lê os controles de mídia do Windows, sem login e sem internet.
- **Sem consulta automática de limites.** Ela gastava cota do Claude sozinha. O clique manual continua.
- **Sem atalhos globais.** `Ctrl+Alt` é o `AltGr` do teclado ABNT2, então digitar certos caracteres acionava o app.
- **Projects** também encontra os projetos usados no aplicativo do Claude, não só no terminal.
- **Servers** não trata mais banco de dados como site.
- **Mais espaço** entre os componentes e a borda do painel.
- **Removidos:** criador de abas, formulário de novo agente, tarefas, notas, calendário, cronômetro, relógios, bateria, rede, downloads e as telas de demonstração.

## Instalar

Ainda não há instalador. Compile com o [SDK do .NET 10](https://dotnet.microsoft.com/download):

```powershell
git clone https://github.com/GabrielCaetano1/AgentIsland-Windows.git
cd AgentIsland-Windows
dotnet publish src/Island.Lab -c Release -o app
.\app\IslandLab.exe
```

Para ver com dados de exemplo, sem ler suas sessões do Claude:

```powershell
.\app\IslandLab.exe --showcase
```

> [!NOTE]
> O instalador da página do projeto original instala a versão original, não esta.

## Como funciona

O app não usa WPF, WinForms nem Electron. Ele desenha direto na placa de vídeo.

| Parte | Tecnologia |
|---|---|
| Linguagem | C# com .NET 10 |
| Desenho | Direct2D e Direct3D 11, pela biblioteca [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows) |
| Janela transparente | Win32 e DirectComposition |
| Música | Controles de mídia do Windows (`GlobalSystemMediaTransportControls`), chamados por COM |
| Agentes e uso | Leitura de `~/.claude/sessions` e `~/.claude/projects` |

O código fica em `src/Island.Lab`. As pastas `design/` e `docs/` vieram do original: são estudos de tela e notas, e não fazem parte do app.

## Privacidade

- Não há conta, telemetria nem servidor próprio.
- O app lê os arquivos do Claude Code e não escreve neles. Não usa hooks nem altera o `settings.json` do Claude.
- Clicar no cartão de limites, ou enviar uma pergunta a um agente pela ilha, usa a sua cota do Claude Code.

## Referências

| Projeto | Papel aqui | Licença |
|---|---|---|
| [UsoguiH/dynamic-island-windows](https://github.com/UsoguiH/dynamic-island-windows) | **Base do código.** Este projeto partiu da versão de 24/11/2026 (`9659edf`). | MIT |
| [jeremy-prt/bloub](https://github.com/jeremy-prt/bloub) | **Mascote.** O motor do Bloub, portado para C# pelo projeto original. | MIT |
| [Ebullioscopic/Atoll](https://github.com/Ebullioscopic/Atoll) | **Referência de ideias**, no macOS. | GPL-3.0 |
| [FlorianButz/DynamicWin](https://github.com/FlorianButz/DynamicWin) | **Referência de ideias**, no Windows. | CC BY-SA 4.0 |

Nenhum código do Atoll ou do DynamicWin foi copiado. As licenças dos dois são diferentes da MIT deste projeto e exigem que versões derivadas mantenham a mesma licença. Por isso, só ideias vêm de lá, nunca trechos de código.

Este projeto não é afiliado à Apple, à Anthropic nem ao Spotify.

## Licença

[MIT](LICENSE), © 2026 UsoguiH. Os avisos dos componentes de terceiros estão em [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
