# Dívidas Técnicas, Armadilhas e Notas de Arquitetura

Este documento reúne pontos de atenção recorrentes, armadilhas do Unity Editor/Unity 6 e dívidas técnicas já mapeadas na base de código.

---

## 1. Armadilhas do Unity 6 e do Editor

### APIs Obsoletas (Unity 6)
- **Não** usar `FindObjectOfType` ou `FindObjectsOfType` (geram warnings no Unity 6).
- Usar sempre:
  - `Object.FindFirstObjectByType<T>()` ou `Object.FindAnyObjectByType<T>()`
  - `Object.FindObjectsByType<T>(FindObjectsSortMode.None)` (ou `FindObjectsSortMode.InstanceID` se a ordem importar).

### Serialização de Cenas e Prefabs (`[SerializeField]`)
- Alterar o valor padrão de um campo `[SerializeField]` no C# **não** atualiza instâncias que já tiveram esse campo serializado em um `.unity` ou `.prefab`.
- Se uma cena (ex.: `Custom.unity`) estiver aberta no Unity Editor com modificações pendentes quando um agente editar o arquivo YAML no disco, salvar no Editor sobrescreverá as alterações feitas no disco. Sempre avise o usuário para recarregar a cena (`Reload`) caso edite `.unity`/`.prefab` externamente.

### Comandos no Ambiente Windows (PowerShell)
- `rg` (ripgrep) não está instalado neste ambiente; utilize `Get-ChildItem` + `Select-String` no PowerShell para buscas em arquivos.

---

## 2. Dívidas Técnicas Mapeadas em `Assets/Scripts/Settings/`

Uma auditoria nos scripts de configuração (`Assets/Scripts/Settings/`) identificou os seguintes pontos pendentes de refatoração:

1. **`VideoSettingsTab.ApplyContrast`**:
   - Faz `return` antecipado quando `contrastOverlaySprite == null`, impedindo que o valor de contraste seja salvo em `PlayerPrefs` quando a configuração é alterada fora de uma cena com o overlay presente.
2. **`RebindManager`**:
   - Não implementa `ISettingsTab` (diferente das demais abas de configuração), criando tratamento especial acoplado no `ConfigManager`.
   - Possui registro de lambda em callback sem desinscrição limpa (risco de vazamento/duplicação de listener).
   - Contém strings hardcoded em PT-BR fora do sistema de localização.
3. **`ColorSettingsTab`**:
   - Callback de `DropdownField` registrado sem remoção correspondente no `OnDisable`/cleanup.
   - Contém strings hardcoded em PT-BR fora do sistema de localização.
4. **`SignalColorManager`**:
   - `DEFAULT_PRESET_IDX` e `DEFAULT_CLEAR_IDX` não coincidem com os valores efetivos de `Palettes[0]`, podendo gerar inconsistência ao resetar cores para o padrão.
5. **Colisão de Nome em `AudioSettings`**:
   - A classe `AudioSettings` colide com `UnityEngine.AudioSettings`, exigindo qualificação explícita ou renomeação futura (ex.: `AudioSettingsTab`).
6. **Elementos não utilizados em `ConfigManager` / USS**:
   - Classe CSS `.tab-button-active` sem uso efetivo e referência morta a `btnBack` em `ConfigManager`.

---

## 3. Pontos Desatualizados no `context.md` (Referência Rápida)

Ao consultar `Assets/.agents/context.md`, considere as seguintes atualizações já aplicadas no projeto:

- **Rótulos de sinais**: Não são mais renderizados via Canvas (`SignalLabelRenderer`); o sistema atual é world-space via `SignalLineRenderer.cs` + `SignalLabelGroup.cs` (`InputLabel.prefab`).
- **Menu de tutorial**: O layout ativo é `TutorialMenu.uxml` (não `HowToPlayMenu.uxml`).
- **Tela de loading e 16:9**: Adicionados `LoadingScreenManager.cs`, `LoadingWaveText.cs` e `AspectRatioEnforcer.cs` (documentados em `webgl_urp_and_loading.md`).
- **Coordenadas e extensões de fase**: Documentadas em `level_coordinates_and_rendering.md`.

---

## 4. Versionamento, Commits e CI/CD

Referência completa em `Docs/Versionamento.md`, `.github/workflows/release.yml` e `scripts/ci_release.py`:

- **Regra de Versão (`MAJOR.MINOR.PATCH`)**:
  - **`MAJOR` (`1.0.0`)**: **Bloqueado no CI** (ignora `!` e `BREAKING CHANGE`). Só é alterado manualmente na `main` com aval da equipe (`python scripts/set_unity_version.py 1.0.0` + tag `v1.0.0`).
  - **`MINOR` (`0.X.0`)**: Sobe automaticamente **apenas ao fazer merge na `main`** (via merge commit de `develop` → `main`). Atualiza `ProjectSettings.asset`, gera `CHANGELOG.md`, cria 1 commit + tag anotada e publica a GitHub Release.
  - **`PATCH` (`0.X.Y`)**: Sobe automaticamente a cada push na `develop` refletindo a quantidade de commits reais (sem merges nem `[skip ci]`) desde a última tag `vX.Y.0`, atualizando apenas `ProjectSettings.asset`.
- **Padrão de Commits para Agentes**:
  - Os prefixos organizam apenas o `CHANGELOG.md` (não forçam `MINOR`/`MAJOR`):
    - `feat:` (sinônimos: `feature`, `add`, `new`) → **Features**
    - `fix:` (sinônimos: `bugfix`, `adjust`, `update`, `improve`, `tweak`, `ajuste`, `correcao`, `correção`) → **Fixes & Adjustments**
    - `art:` / `ui:` (sinônimos: `arte`, `ux`, `visual`) → **Art & UI**
    - `level:` / `balance:` (sinônimos: `fase`, `gameplay`) → **Level & Gameplay**
    - `perf:` / `refactor:` → **Performance & Refactor**
    - `docs:` (`doc`) → **Documentation**
    - `chore:`, `ci:`, `style:`, `test:`, `build:` → ocultos do changelog
    - Sem prefixo → **General Updates** (nunca quebra o CI e conta normalmente no `PATCH`).
