# WebGL (Unity Play), URP 2D, Resolução 16:9 e Tela de Loading

Este documento registra as decisões de arquitetura e armadilhas críticas para builds **WebGL (Unity Play)** e renderização **URP 2D** no FlipNflop.

---

## 1. Cenas Ativas e Input System

- **Cenas de build**: `Assets/Scenes/MenuWEB.unity` e `Assets/Scenes/Custom.unity`.
- **Input System**: O projeto usa exclusivamente o **New Input System** (`ProjectSettings.asset`).
  - **Regra**: Todo `EventSystem` (incluindo `EventSystem.prefab` e `MenuWEB.unity`) deve usar `InputSystemUIInputModule` — **nunca** `StandaloneInputModule`, que lança `InvalidOperationException` em runtime.

---

## 2. Proporção Estrita 16:9 (`AspectRatioEnforcer`)

Para evitar cortes de layout ou barras inconsistentes em telas ultrawide ou no embed do Unity Play:

- **`Assets/Scripts/Common/AspectRatioEnforcer.cs`**:
  - Auto-inicializado via `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]` com `[DefaultExecutionOrder(-1000)]`.
  - Cria automaticamente uma `LetterboxBackdropCamera` (`depth = -1000`, `backgroundColor = Color.black`, `cullingMask = 0`) para pintar as faixas pretas de letterbox/pillarbox.
  - Ajusta o `Camera.rect` de todas as câmeras para exatamente `16:9`.
  - Aplica clamping em porcentagem equivalente no `rootVisualElement` de todos os `UIDocument`s ativos com `overflow: hidden`.
- **`Assets/UI Toolkit/PanelSettings.asset`**:
  - Configurado com `m_ReferenceResolution: {x: 1300, y: 731}` (16:9) e `m_ScreenMatchMode: 2` (`Shrink`).

---

## 3. Regras de URP 2D Camera Stack (Crítico para WebGL)

> [!CAUTION]
> **Nunca** use `CameraClearFlags.Depth` em uma **URP Base Camera** para tentar renderizar sobre outra câmera. Em WebGL, o framebuffer é limpo para preto, escondendo completamente a cena por trás.

- Para renderizar UI/efeitos transparentes sobre a cena principal no URP 2D:
  - Configure a câmera auxiliar como `CameraRenderType.Overlay` (`UniversalAdditionalCameraData.renderType`) e adicione-a ao `cameraStack` da `Camera.main`.
- Durante trocas de cena (quando não existe `Camera.main` válida):
  - Alterne temporariamente a câmera persistente para `CameraRenderType.Base` com `SolidColor` (fundo opaco), e retorne para `Overlay` assim que a nova cena carregar.

---

## 4. Tela de Loading Persistente (World-Space)

A tela de loading foi construída em **world-space** (sem Canvas e sem UI Toolkit) para evitar flickers entre trocas de cena e funcionar de forma idêntica em WebGL e Standalone.

- **Scripts**:
  - `Assets/Scripts/Level/Loading/LoadingScreenManager.cs` (`DontDestroyOnLoad`; instancia automaticamente `Assets/Resources/LoadingScreen.prefab` se `Instance == null`).
  - `Assets/Scripts/Level/Loading/LoadingWaveText.cs` (animação de onda por caractere em `TMP_Text` usando `Time.unscaledTime`).
- **Isolamento de Camada**:
  - Layer `8` (`LoadingUI` em `ProjectSettings/TagManager.asset`).
  - A `LoadingCamera` usa `cullingMask = 1 << loadingLayer` para nunca renderizar objetos da cena de jogo atrás da tela de loading.
- **Fluxo de Transição**:
  1. Acionada a partir de `MenuManager.cs`, `ResultScreenController.cs` e `UploadMenuManager.cs`.
  2. Durante o carregamento assíncrono, `LoadingCamera` opera como `Base` (`SolidColor`) cobrindo a tela.
  3. No callback `SceneManager.sceneLoaded`, os `UIDocument`s da nova cena são ocultados sincronamente antes do primeiro frame visível, evitando flash de UI.
  4. Ao finalizar o carregamento, `LoadingCamera` vira `Overlay` no `cameraStack` de `Camera.main` e faz fade-out usando `Time.unscaledDeltaTime` (funciona mesmo se `Time.timeScale == 0`).

### Armadilha de WebGL no TextMeshPro (`LoadingWaveText`)
- **Nunca** chame `TMP_TextInfo.CopyMeshInfoVertexData()` em código que possa rodar no primeiro frame ou em WebGL sem malha populada: isso dispara `ArgumentNullException: Value cannot be null (Parameter name: sourceArray)` dentro de `System.Array.Copy` no build WebGL.
- Em `LoadingWaveText.cs`, manipule diretamente `textInfo.meshInfo[materialIndex].vertices` em `LateUpdate()` sempre com checagens de `null` e limites de índice (`materialIndex`, `vertexIndex + 3 < vertices.Length`).
