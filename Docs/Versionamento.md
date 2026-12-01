[← Voltar para a página inicial](../README.md)

---

# Versionamento e CI/CD

O **FlipNflop** utiliza um esquema de versionamento `MAJOR.MINOR.PATCH` adaptado para desenvolvimento de jogos no Unity, separando claramente **o que mudou** (tipo de commit no changelog) de **quando a versão muda** (branch e governança da equipe).

---

## 1. Significado dos Números (`MAJOR.MINOR.PATCH`)

| Número | Exemplo | Quando muda | Quem pode acionar |
| :--- | :---: | :--- | :--- |
| **MAJOR** | `0.15.x` → `1.0.0` | **Bloqueado no CI.** Reservado para marcos oficiais do jogo (ex.: lançamento `1.0.0`). | Processo manual após aval de toda a equipe. |
| **MINOR** | `0.15.x` → `0.16.0` | **Apenas ao fazer merge na `main`** (produção). Zera o `PATCH`, gera `CHANGELOG.md`, cria tag e GitHub Release. | Controlado por quem aprova o merge na `main`. |
| **PATCH** | `0.15.0` → `0.15.34` | **Automático a cada push na `develop`.** Reflete a quantidade de commits reais desde a última tag `vX.Y.0`. | Qualquer membro da equipe ao enviar commits para `develop`. |

> **Por que isso resolve o problema antigo?**
> Antes, usar `feat:` subia o `MINOR` automaticamente em qualquer push, forçando a equipe a marcar tudo como `fix:`. Agora, os prefixos de commit servem **apenas para organizar o `CHANGELOG.md`** — nenhum commit sozinho sobe `MINOR` ou `MAJOR`.

---

## 2. Fluxo de Branches

- **`develop` (Desenvolvimento):** Branch principal de trabalho da equipe.
  - Pode receber commits diretamente ou via branches de feature (`feature/nome-da-feature`).
  - A cada push na `develop`, o CI conta quantos commits reais (ignorando merges e commits `[skip ci]` do bot) existem desde a última tag `vX.Y.0` e atualiza o `bundleVersion` em `ProjectSettings/ProjectSettings.asset` para `X.Y.<qtd_commits>`.
  - Não gera spam de tags nem de GitHub Releases na `develop`.

- **`main` (Produção):** Branch de versões consolidadas/entregáveis.
  - Quando a `develop` estiver pronta para fechar um ciclo/versão, faz-se o **merge de `develop` → `main`** (via Pull Request com merge commit).
  - O CI sobe automaticamente o `MINOR` (`X.(Y+1).0`), agrupa todos os commits desde a última release no `CHANGELOG.md`, atualiza o `ProjectSettings/ProjectSettings.asset`, cria **1 único commit** + tag anotada `vX.(Y+1).0` e publica a **GitHub Release** com as notas reais da versão.
  - No próximo commit feito na `develop` após o merge, a contagem do `PATCH` reinicia automaticamente em `1` (`X.(Y+1).1`).

---

## 3. Padrão de Commits (Conventional Commits)

Todos os commits devem seguir o formato:

```text
<tipo>(escopo opcional): <descrição curta>
```

Os tipos definem **em qual seção do `CHANGELOG.md`** a mudança aparecerá quando houver release na `main`:

| Tipo Principal | Sinônimos Aceitos | Seção no `CHANGELOG.md` | Exemplos |
| :--- | :--- | :--- | :--- |
| `feat` | `feature`, `add`, `new` | **Features** | `feat(player): add death animation`, `feat: add rat enemy` |
| `fix` | `bugfix`, `adjust`, `update`, `improve`, `tweak`, `ajuste`, `correcao`, `correção` | **Fixes & Adjustments** | `fix(webgl): prevent loading screen crash`, `adjust(camera): tune tracking offset` |
| `art`, `ui` | `arte`, `ux`, `visual` | **Art & UI** | `art: add spiderweb shader texture`, `ui(menu): adjust rebind spacing` |
| `level`, `balance` | `fase`, `gameplay` | **Level & Gameplay** | `level: extend end of stage by 10 tiles` |
| `perf`, `refactor` | — | **Performance & Refactor** | `refactor(settings): unify tab initialization` |
| `docs` | `doc` | **Documentation** | `docs: update versioning guide` |
| *(sem prefixo / outro)* | — | **General Updates** | `Mexe na movimentação e adiciona pressionar para pular` |
| `chore`, `ci`, `style`, `test`, `build` | — | *(oculto do changelog)* | `chore: update .gitignore`, `ci: refine release workflow` |

> **Esqueceu o prefixo? Sem problema!**
> Commits sem prefixo (ou com um tipo diferente) **não quebram o CI**: eles continuam contando normalmente no `PATCH` da `develop` e aparecem automaticamente na seção **General Updates** quando sair a release na `main`.

> **Nota sobre `!` e `BREAKING CHANGE`:** O CI **ignora** marcadores de breaking change para fins de versionamento, garantindo que o `MAJOR` nunca seja alterado por acidente.

---

## 4. Como Funciona a Automação (CI)

A automação vive em dois arquivos:
- **Workflow:** `.github/workflows/release.yml`
- **Script:** `scripts/ci_release.py` (Python padrão, sem dependências externas)

### Resumo dos Jobs
1. **`patch-develop` (push na `develop`)**
   - Roda `python3 scripts/ci_release.py --mode patch`.
   - Atualiza apenas `ProjectSettings/ProjectSettings.asset` com `MAJOR.MINOR.<qtd_commits>`.
   - Faz 1 commit `chore(version): bump bundleVersion to X.Y.Z [skip ci]` (somente se o valor mudou).
2. **`release-main` (push/merge na `main`)**
   - Roda `python3 scripts/ci_release.py --mode minor --release-notes-file /tmp/release_notes.md`.
   - Atualiza `ProjectSettings/ProjectSettings.asset` e adiciona o bloco categorizado no topo do `CHANGELOG.md`.
   - Faz **1 único commit** `chore(release): vX.Y.0 [skip ci]`, cria a tag anotada `vX.Y.0` apontando para esse commit, faz push com `--follow-tags` e cria a GitHub Release com o conteúdo gerado.

> **Testando localmente (sem alterar arquivos):**
> ```bash
> python scripts/ci_release.py --mode patch --dry-run
> python scripts/ci_release.py --mode minor --dry-run
> ```

---

## 5. Como Fazer uma Release `MINOR` (Ex.: `0.15.x` → `0.16.0`)

Uma versão `MINOR` é gerada automaticamente sempre que a `develop` é mesclada na `main`.

### Opção A — Pelo GitHub (Recomendado)
1. Acesse o repositório no GitHub e abra um **Pull Request** com:
   - **base:** `main` ← **compare:** `develop`
2. Revise as alterações e aguarde a aprovação de quem controla a `main`.
3. Clique em **Merge pull request** usando **Create a merge commit** *(evite "Squash and merge", pois o merge commit permite que o contador de `PATCH` da `develop` zere automaticamente sem precisar fazer merge de volta)*.

### Opção B — Pelo Terminal
```bash
git checkout main
git pull origin main
git merge develop
git push origin main
```

### O que o CI faz automaticamente após o merge
1. Calcula a próxima versão `MINOR` (ex.: `0.15.x` → `0.16.0`).
2. Agrupa todos os commits desde a última tag `vX.Y.0` no `CHANGELOG.md` por categoria (`Features`, `Fixes & Adjustments`, `Art & UI`, `General Updates`, etc.).
3. Atualiza `bundleVersion` em `ProjectSettings/ProjectSettings.asset` para `0.16.0`.
4. Cria **1 único commit** `chore(release): v0.16.0 [skip ci]`, a tag `v0.16.0` e publica a **GitHub Release** com as notas reais.
5. No próximo push feito na `develop`, o `PATCH` reinicia automaticamente em `1` (`0.16.1`).

---

## 6. Como Lançar a Versão `1.0.0` (ou Qualquer `MAJOR`)

Como o `MAJOR` é intencionalmente **bloqueado no CI**, a transição para `1.0.0` (ou `2.0.0`, etc.) é feita manualmente na `main` somente após aprovação da equipe:

1. **Garanta que a `main` está atualizada com tudo que entra na `1.0.0`** (merge da `develop` finalizado e testado).
2. **Atualize a versão do Unity para `1.0.0`:**
   ```bash
   python scripts/set_unity_version.py 1.0.0
   ```
3. **Atualize o `CHANGELOG.md`** adicionando no topo a seção oficial da versão `1.0.0` com os destaques do lançamento.
4. **Faça o commit com `[skip ci]` e crie a tag anotada `v1.0.0`:**
   ```bash
   git add ProjectSettings/ProjectSettings.asset CHANGELOG.md
   git commit -m "chore(release): v1.0.0 [skip ci]"
   git tag -a v1.0.0 -m "Release v1.0.0"
   git push origin main --follow-tags
   ```
5. **Publique a GitHub Release** na aba *Releases* do repositório selecionando a tag `v1.0.0` e colando as notas de lançamento.

### O que acontece depois da `1.0.0`?
**Não é preciso alterar nada no CI.** Como o `scripts/ci_release.py` sempre busca a maior tag no formato `vX.Y.0`, assim que `v1.0.0` existir:
- Os próximos pushes na `develop` passarão automaticamente para `1.0.1`, `1.0.2`, `1.0.3`...
- O próximo merge na `main` gerará automaticamente `1.1.0` (`v1.1.0`).
- E o `MAJOR` continuará bloqueado (nunca subirá para `2.0.0` sem repetição do processo manual).
