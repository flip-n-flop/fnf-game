# Coordenadas de Fase, Gameplay e Rendering (FlipNflop)

Este documento complementa o `context.md` com as convenções geométricas da fase, o ciclo de vida do jogador, a renderização de sinais em world-space e os shaders customizados do projeto.

---

## 1. Sistema de Coordenadas da Fase (Eixo X)

O alinhamento entre o terreno (`Tilemap`), os sinais de entrada (`SignalLineRenderer`), o desenho do jogador (`SignalPath`), a câmera (`CameraController`) e a detecção de fim de fase (`LevelManager`) depende das constantes abaixo. Ao alterar qualquer uma delas, revise as demais para manter o sincronismo.

| Parâmetro / Constante | Arquivo | Valor Atual | Papel |
| :--- | :--- | :---: | :--- |
| `clockStepX` | `LevelJsonLoader.cs` | `6` tiles | Largura de 1 ciclo de clock no diagrama. |
| `startX` | `LevelJsonLoader.cs` | `10` | X inicial do 1º ciclo de clock (inclui 1 ciclo extra de lead-in). |
| `minDrawX` | `SignalPath.cs` | `4` | X a partir do qual o jogador começa a desenhar o traço de teia. |
| `spawnTargetX` | `PlayerController.cs` | `6` | X de destino da caminhada de entrada (intro walk) da aranha. |
| `levelEndX` | `LevelManager.cs` | `startX + diagramEndX` | X onde termina o último ciclo de clock do diagrama. |
| `phaseSlackTiles` | `LevelManager.cs` | `2f` | Folga após `levelEndX` antes de encerrar o controle (`phaseEndX = levelEndX + 2`). |
| `terrainExtendRight` | `LevelJsonLoader.cs` | `10` tiles | Extensão de terreno após o fim do diagrama para a saída da aranha. |
| `LEAD_IN_LENGTH` | `SignalLineRenderer.cs` | `10f` | Extensão fixa dos sinais para a esquerda antes do 1º ciclo de clock. |
| `EXTEND_RIGHT_LENGTH` | `SignalLineRenderer.cs` | `10f` | Extensão fixa dos sinais para a direita após o último ciclo de clock. |
| `minX` | `CameraController.cs` | `17` | Limite mínimo (esquerdo) do centro da câmera. |
| `targetViewportX` | `CameraController.cs` | `0.4f` | Posição horizontal da aranha na tela (40% da esquerda) em que a câmera começa a acompanhar. |
| Limite direito da câmera | `CameraController.cs` | `levelEndX + 10f` | Borda direita visível da câmera (`maxX` calculado a partir de `levelEndX + 10f - halfWidth`). |

### Regras dos Sinais nas Extensões
- **Início da fase (lead-in antes de `startX`)**:
  - Os sinais de entrada (`J`, `K`, `PRE`, `CLR`, etc.) permanecem fixos no valor inicial que terão ao começar o diagrama.
  - O **Clock (`CLK`)** fica fixo em `0` se a borda ativa for de subida (*rising edge*) e fixo em `1` se a borda ativa for de descida (*falling edge*).
- **Fim da fase (após `levelEndX`)**:
  - Todos os sinais (incluindo `CLK`) ficam fixos repetindo o valor imediatamente posterior à última transição.
  - A aranha para de desenhar ao atingir `phaseEndX` (`levelEndX + phaseSlackTiles`), perde o controle do jogador e sai caminhando pela direita da tela (`StartOutroWalk`).

---

## 2. Sinais e Rótulos em World-Space

- **`Assets/Scripts/Level/Rendering/SignalLineRenderer.cs`**:
  - Renderiza os sinais do diagrama em world-space usando `LineRenderer` com cores gerenciadas por `SignalColorManager`.
  - Aplica `LEAD_IN_LENGTH` à esquerda e `EXTEND_RIGHT_LENGTH` à direita.
- **`Assets/Scripts/Level/Rendering/SignalLabelGroup.cs`** + **`InputLabel.prefab`**:
  - Substituiu o antigo esquema baseado em Canvas para rótulos de sinais (`J`, `K`, `PRE`, `CLR`, `CLK`).
  - Cada badge em world-space contém `LabelBright`, `LabelHolo` e `OverlineGroup` (barra de negação para sinais *active-low* como $\overline{\text{PRE}}$ / $\overline{\text{CLR}}$).
  - Quando `OverlineGroup` está desativado, aplica `noOverlineTextOffsetY` (`0.08f`) para centralizar verticalmente o texto no badge.

---

## 3. Ciclo de Vida do `PlayerController` e Física 2D

### Estados de Execução
1. **Intro Walk (`isIntroWalking`)**: A aranha entra caminhando até `spawnTargetX` (`6`).
2. **Expansão da Guia (`isGuideExpanding`)**: A barra/guia vertical do jogador expande até `guideMaxWorldRadius` (`25f`).
3. **Gameplay Ativo**: Jogador controla movimento/pulo enquanto `SignalPath` registra o traço a partir de `minDrawX` (`4`).
4. **Encerramento Normal (`isGuideCollapsing` → `isOutroWalking`)**: Ao alcançar `phaseEndX`, o jogador perde o controle, a guia recolhe, o desenho para e `StartOutroWalk` faz a aranha sair da tela pela direita antes de acionar a validação do diagrama.
5. **Morte (`isDead` → `DeathAnimationRoutine`)**:
   - Animação estilo Mario: congela em pose idle, faz arco para cima e cai para fora da tela.
   - Recolhe a barra guia da aranha (mesmo comportamento do fim de fase) e chama `FinalizeAndCheckPath` após o atraso da queda.

### Física 2D (Sem Perda de Inércia no Pouso)
- O material `NoFrictionNoBounce.physicsMaterial2D` (atrito `0`, elasticidade `0`) **deve** estar atribuído tanto no `BoxCollider2D` de `Player.prefab` quanto no `CompositeCollider2D` do terreno em `Assets/Scenes/Custom.unity`.
- Sem esse material nos dois colliders, o personagem sofre perda brusca de velocidade horizontal ao tocar o chão.

---

## 4. Shaders Customizados (`Assets/Rendering/`)

| Shader | Uso Principal |
| :--- | :--- |
| `Line_Spiderweb.shader` (`Custom/Line_Spiderweb`) | Traço desenhado pelo jogador (`PlayerSpiderwebLine.mat` no `LineRenderer` de `SignalPath`): cordão de teia irregular com poros internos, fios ondulados e gotas de orvalho opcionais. |
| `Sprite_PlayerGuide.shader` | Barra/guia visual que acompanha a aranha durante o gameplay. |
| `Sprite_Holographic.shader` | Efeito holográfico aplicado em rótulos/elementos de sinal (`LabelHolo`). |
| `Sprite_GradientMap.shader` | Mapeamento de paleta/contraste em sprites (controlado por `GradientMapController`). |
| `Sprite_Halftone.shader` | Efeito halftone estilizado em elementos visuais. |
| `Sprite_SolidColor.shader` | Preenchimento sólido simples para overlays/sprites auxiliares. |

---

## 5. UI Toolkit — Estrutura Atualizada

- **Layouts principais (`Assets/UI Toolkit/Layouts/`)**:
  - `MainMenu.uxml` (referencia `TutorialMenu.uxml`, **não** `HowToPlayMenu.uxml`).
  - `TutorialMenu.uxml` (tela de tutorial / como jogar).
  - `ConfigMenu.uxml` (inclui tags `<Style>` apontando para `MainMenu.uss` e `Panel.uss` para renderizar corretamente no UI Builder).
  - `HUDLabels.uxml`, `GameMenu.uxml`, `ResultScreen.uxml`, `UploadMenu.uxml`.
- **Títulos com sombra dupla**: Títulos estilizados usam pares `TitleText` + `TitleTextShadow`; ao atualizar texto via código ou localização, ambos devem ser sincronizados.
- **Responsividade**: Evitar dimensões fixas em pixels (como `1300px`/`691px`) em `HUDLabels.uss` e `MainMenu.uss`; o enquadramento 16:9 é garantido globalmente por `AspectRatioEnforcer` e `PanelSettings.asset`.
