---
order: 140
description: "Создание скриптовых инструментов: формат файла tools/, argument-schema, behaviours, approval-level, sync, json-input, json-output, run-terminal, params-schema и что получает и возвращает тело."
tags: [создание инструмента, файл инструмента, tools/, argument-schema, behaviours, approval-level, json-input, json-output, run-terminal, lua, python, asyncLua]
---
# Создание инструментов

Это полный контракт файла скриптового инструмента. Что такое инструмент и как он ведёт себя в интерфейсе, см. в [Инструменты](../addons/tools.md). Общие поля `title`, `category`, `tags`, `icon`, `order`, `aliases`, `enabled` и `visibility` описаны в [Общих полях frontmatter](frontmatter.md).

## Файл и имя

Скриптовый инструмент - это один файл `tools/<name>.<ext>` в паке аддонов. Имя инструмента - это имя файла без расширения. Расширение выбирает язык, стиль комментариев для frontmatter и место, где скрипт может работать:

| Расширение | Язык | Frontmatter | Где работает |
|---|---|---|---|
| `.lua`, `.alua` | Lua (AsyncLua) | `--[[` ... `]]` | Любая сборка |
| `.py` | Python | `"""` ... `"""` | Сборка Desktop; нужен Python или виртуальное окружение |
| `.sh` | Bash | строки с `#` перед `---` (`#---`) | Сборка Desktop; нужен bash (на Windows - Git Bash) |
| `.ps1` | PowerShell | строки с `#` перед `---` (`#---`) | Сборка Desktop; `pwsh` 7 или Windows PowerShell 5.1 |
| `.bat`, `.cmd` | Batch | строки с `REM ` перед `---` (`REM ---`) | Только Windows |

Lua-файлы работают на **AsyncLua** - расширенной версии Lua с поддержкой `async`/`await`, поэтому в теле доступен `await`. Lua - предпочтительный язык: он работает в любой сборке и имеет API приложения.

```lua
--[[
description: Counts the entries of a directory and reports how many there are.
argument-schema: |
  {"type":"object","properties":{"path":{"type":"string","description":"Directory to count","main":true}},"required":["path"]}
behaviours:
  - directory-read
--]]
local count = #fs.list(tool_args.path)
print(("%d entries"):format(count))
```

## Поля

| Поле | Что оно значит |
|---|---|
| `description` | То, что читает модель, решая, вызвать ли инструмент. Опишите, что инструмент делает и когда его использовать. Для скриптовых аддонов отсутствие описания даёт диагностику. |
| `argument-schema` | JSON Schema, записанная как YAML-**строка**: блок `|` или строка в кавычках. По умолчанию используется `{"type":"object","additionalProperties":false}`. Внесите в схему каждый аргумент, который читает тело, с описанием. |
| `behaviours` | Возможные эффекты инструмента. Правила подтверждения используют эти флаги. Список см. ниже. |
| `approval-level` | Правило подтверждения по умолчанию: `policy-based` (по умолчанию), `policy-ask-or-disallow`, `policy-approve-or-ask`, `policy-auto-approve-unless-disallowed`, `policy-auto-disallow-unless-approved`, `always-approve`, `always-ask`, `always-disallow`. |
| `sync` | Как инструмент ждёт другие файловые операции: `write`, `read` или `none`. Если поле не задано, оно выводится из `behaviours`: инструмент, который может писать или чей эффект непредсказуем, берёт `write`; только читающий - `read`; без файловых поведений - `none`. |
| `json-input` | Как передаётся `tool_args`: `auto` (по умолчанию, обычная структура языка), `true` (JSON-строка, которую тело разбирает само), `false` (требуется обычное значение). Bash и Batch всегда получают JSON-текст, поэтому `false` для них не разрешён. |
| `json-output` | `true` - весь stdout является JSON; `"<BEGIN>*<END>"` - JSON находится между маркерами. В шаблоне должна быть ровно одна неэкранированная `*`; буквальная звёздочка записывается как `\*`. Доступно для Python и оболочечных языков, но не для Lua. |
| `run-terminal` | Запускает скрипт в интерактивном терминале, прикреплённом к карточке инструмента: без тайм-аута, работает ввод с клавиатуры. Несовместимо с `json-output`. |
| `wait` | Только с `run-terminal`: `true` (по умолчанию) ждёт завершения скрипта, `false` открепляет его. |
| `params-schema` | Объявляет настройки для блока **Параметры** на карточке инструмента. Тело читает их через `params`. Формат схемы см. в [Общих полях frontmatter](frontmatter.md). |

### Подробности `argument-schema`

Схема аргументов - это объект JSON Schema, записанный как YAML-строка. Два ключа внутри схемы специфичны для dASS:

- `main: true` помечает основной аргумент. Когда пользователь вызывает `/tool:<name> <значение>`, значение передаётся этому аргументу.
- `kind: "file" | "directory" | "fileOrDirectory"` помечает строковый аргумент как путь файловой системы. По нему работает автодополнение путей, а правила спецификаторов считают значение путём, а не обычным текстом.

Пример:

```json
{
  "type": "object",
  "properties": {
    "path": { "type": "string", "description": "File to read", "main": true, "kind": "file" },
    "offset": { "type": "integer", "description": "First line to read" }
  },
  "required": ["path"],
  "additionalProperties": false
}
```

### Значения `behaviours`

Флаги записываются списком YAML, строкой через запятую или одним значением:

`file-directory-create`, `file-read`, `file-edit`, `file-delete`, `directory-read`, `directory-edit`, `directory-delete`, `semantic-memory-read`, `semantic-memory-write`, `semantic-memory-delete`, `semantic-memory-clear`, `database-read`, `database-change`, `database-custom-connect`, `read-secrets`, `access-outside-workdir`, `workdir-change`, `clipboard-write`, `clipboard-read`, `internet-access`, `long-running-task`, `execute-external-process`, `possibly-unexpected`, `run-terminal`, `user-interaction`, `agent-execution`, `addon-pack-edit`, `prompt-edit`, `script-edit`.

Это поле важно для безопасности: если инструмент делает что-то, чего здесь нет, он может пройти автоматическое одобрение пользователя, делая больше, чем заявлено.

## Что тело получает и возвращает

Тело получает:

- `tool_args` - аргументы вызова от модели: таблицу Lua (`tool_args.path`), словарь Python (`tool_args["path"]`), объект PowerShell (`$tool_args.path`) или JSON-текст для Bash и Batch. При `json-input: true` Lua, Python и PowerShell тоже получают JSON-строку.
- `params` - пользовательские настройки из `params-schema`, если схема объявлена. Это отдельно от `tool_args`. Если схема не объявлена, `params` отсутствует.

**Lua (AsyncLua)** - внутри процесса, `await` работает:

- `print(...)` добавляет строку вывода; `return` возвращает результат инструмента.
- `dass.tool.current_call()` возвращает хендл `tool_call` выполняющегося вызова (или `nil` вне вызова) и позволяет показывать живой вывод: `call:write(...)`, `call.status_icon = icon` (ссылка на иконку - см. [Иконки](../developers/icons.md)), `call.status_title = title`, `call.progress = current` (`call.progress_min`/`call.progress_max` для диапазона), `call.use_markdown = true`, `call:complete(true)`.
- Ошибка во время выполнения становится неуспешным результатом инструмента с текстом ошибки.
- У Lua нет канала stdout и терминала, поэтому `json-output` и `run-terminal` для Lua-файлов отклоняются.

**Python, Bash, PowerShell, Batch** - внешние процессы:

- **stdout - это канал результата.** Код выхода `0` означает успех; любой другой код - ошибку с приложенным выводом или текстом ошибки.
- При `json-output: true` весь stdout должен быть JSON. При шаблоне с маркерами вроде `"<BEGIN>*<END>"` dASS извлекает JSON между маркерами.
- Потоковый вывод (`dass.tool.current_call()`) и чат-API приложения доступны только в Lua.
- Python требует Python или виртуальное окружение и сборку Desktop.

**Кодировки:** пишите `.py` и `.sh` в UTF-8 без BOM; `.ps1` - в UTF-8 **с** BOM (Windows PowerShell 5.1 читает `.ps1` без BOM в системной ANSI-кодировке). Batch-файлы пишутся с ASCII-преамбулой, чтобы кириллические аргументы переживали любую кодовую страницу.

## Проверка и частые ошибки

После редактирования файла сохраните его. Изменение подхватывается без перезапуска (или в конце текущего шага ассистента, если файл записал ассистент). Проверьте карточку в **Настройки чата → Аддоны → Инструменты** на диагностику, затем вызовите инструмент из чата командой `/tool:<name> ...` или попросите ассистента им воспользоваться.

Для диагностики написанного аддона вызовите `addon-info` с именем аддона: он явно скажет, если аддона нет в сете аддонов (пак выключен или файл вне сканируемых папок), если у него фатальная диагностика и если он выключен для агента, а также покажет диагностику аддона - фатальную и нефатальную.

Частые проблемы:

- **Неверные маркеры frontmatter для языка.** Lua использует `--[[` ... `]]`, Python `"""` ... `"""`, Bash/PowerShell `#---`, Batch `REM ---`. Копирование frontmatter между языками ломает файл.
- **`argument-schema` - YAML-маппинг, а не строка.** Голый `{...}` игнорируется; используйте блок `|` или кавычки.
- **Аргумент читается телом, но отсутствует в схеме.** Модель не может его передать, и предупреждения не будет.
- **`#` внутри значения в frontmatter Bash или PowerShell.** YAML считает его комментарием и обрезает строку. Заключите значение в кавычки или переформулируйте.
- **`json-output` или `run-terminal` у Lua-инструмента.** Отклоняются при загрузке: у Lua нет stdout и терминала.
- **`run-terminal` вместе с `json-output`.** Отклоняются при загрузке: у терминала нет отдельного вывода для разбора.
- **`json-input: false` для Bash или Batch.** Отклоняется при загрузке: эти языки всегда получают JSON-текст.
- **Инструмент не предлагается модели.** Инструмент выключен или скрыт для этого агента либо на его карточке есть диагностика.

## См. также

- [Инструменты](../addons/tools.md) - что такое инструмент, как им пользоваться и настраивать его.
- [Общие поля frontmatter](frontmatter.md) - поля, общие для всех аддонов, включая `params-schema`.
- [Создание слеш-команд](commands.md) - как `/tool:<name>` собирает аргументы.
- [Создание аддонов](../authoring.md) - куда класть файлы аддонов и как их проверять.
