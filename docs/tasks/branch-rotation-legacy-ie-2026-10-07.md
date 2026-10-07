# Новые ветки и задания — 07.10.2026 16:49 МСК

Последнее прямое поручение пользователя **отменяет ожидание до MERGE-VAL-02 для создания этих веток**. А получает исправленное задание IE; Б продолжает исправления. FAILED/BLOCKED результаты00a1dec не становятся принятыми.

| Агент | Новая ветка | Задание |
| --- | --- | --- |
| А | `codex/agent-a-legacy-ie` | [A-IE-01](agent-a-legacy-ie-adapter.md) |
| Б | `codex/agent-b-merge-fixes` | [MERGE-FIX-B-01](agent-b-post-merge-corrections-2026-10-07.md) |

Обе ветки создаются от одного coordination commit: product baseline00a1dec + exact pinned A validation text tools из7808925, то есть текущий B carrier `9c535162b59460707a17d885b6a0ad8f876e38da`. Новых product изменений сейчас нет. Common commit имеет additional parents oldA `f98f44af7129ad486ec217900d795a26ee3b1bd6` и обе старые audit tips: так сохранены все опубликованные ветки/evidence/browser experiments, без копирования их source/PNG в рабочее дерево. Это сохранение ancestry, **не утверждение что эксперименты были интегрированы/приняты**. Manifest: branch-rotation-legacy-ie-2026-10-07.json.

## Переход каждого агента

```powershell
git status --short
git fetch origin codex/agent-a-legacy-ie codex/agent-b-merge-fixes
# А:
$agentWork = Join-Path (Split-Path (Get-Location).Path -Parent) ('docview-ie-' + [guid]::NewGuid().ToString('N').Substring(0,8))
git worktree add --detach $agentWork origin/codex/agent-a-legacy-ie
# Б использует отдельный новый путь и origin/codex/agent-b-merge-fixes.
```

В новом worktree прочитать свой START-HERE/AGENTS; commit на detached HEAD разрешён. Push только `HEAD:refs/heads/<своя новая ветка>`. Не использовать привычный `git push` со старым upstream, чтобы не воссоздать удалённую ветку. Local branches/worktrees/untracked не удалять. Старые remote refs разрешено удалить только после remote existence новых refs и доказательства сохранения heads в ancestry; проверять точный свежий head перед удалением, не терять поздний push. Main/chore/integration не удалять, tags/submodules не менять.

## Работа и будущая интеграция

Б владеет текущими lifecycle/guard fixes. А — browser adapter/config/engine-neutral process/IPC, ElectronicFormDisplay, Program.cs/solution/csproj wiring. B scope read-only А; browser scope read-only Б. Public surface disposal contract не менять без coordinator transfer. Б приоритетен на общем Windows GUI/SQL/archive стенде; А продолжает код/изолированные тесты, GUI только под доступным lease и отдельным bounded supervisor. Runtime frameworks/OS settings shared не менять.

Сначала review/интеграция исправлений Б без IE ветки, затем А по отдельной команде проверяет exact corrected integration в отдельном validation worktree (свою IE работу сохраняет). При необходимости приостановить только GUI А на validation batch. После принятия IE — отдельная интеграция его narrow patch. Не raw merge старые histories/experimental trees. Screenshots не включать в integration. Проверки соразмерные, successful old full suite не переименовывать в новый SHA.

Пользователь удалил все четыре старые agent refs. 07.10.2026 при проверке GitHub branches API подтверждено: остались только `main`, `chore/update-submodule-urls`, `codex/docview-rewrite`, `codex/agent-a-legacy-ie`, `codex/agent-b-merge-fixes`. История четырёх прежних веток сохранена в parents общего коммита `d56550a5382fff38f1bcd7c89706be1f33b63a0b`. Удаление завершено; повторно удалять или воссоздавать refs не требуется. Local worktrees/untracked сохраняются. Текущие задания и ownership revision12 не изменены; docs-only обновление не требует повторных runtime-проверок.
