# Формат файла данных TodoTray (version 1)

Copyright (c) Andrey "Telefaust" Bogachev

UTF-8 без BOM, JSON. Неизвестные поля (в корне и в задачах) клиент обязан сохранять при перезаписи.

```json
{
  "format": "todotray",
  "version": 1,
  "tasks": [ { ... }, ... ]
}
```

## Задача

| Поле | Тип | Описание |
|---|---|---|
| `id` | string | Уникальный идентификатор (GUID без дефисов) |
| `title` | string | Название |
| `description` | string | Описание, переводы строк — `\n` |
| `repeat` | string | `none` / `daily` / `weekly` / `monthly` / `yearly` |
| `deadline` | string\|null | Только `none`: дедлайн, локальное время `yyyy-MM-ddTHH:mm`; `null` — без срока |
| `done` | bool | Только `none`: выполнена |
| `doneAt` | string\|null | Только `none`: когда выполнена, локальное `yyyy-MM-ddTHH:mm:ss` |
| `time` | string | Регулярные: `HH:mm` |
| `weekday` | int | `weekly`: 1 = пн … 7 = вс |
| `day` | int | `monthly`, `yearly`: 1..31; если в месяце меньше дней — последний день месяца |
| `month` | int | `yearly`: 1..12 |
| `doneUntil` | string | Регулярные: все повторы с моментом ≤ этого (локальное `yyyy-MM-ddTHH:mm:ss`) считаются обработанными |
| `created` | string | UTC, `yyyy-MM-ddTHH:mm:ss.fffZ` |
| `modified` | string | UTC; время последнего изменения содержимого |
| `deleted` | bool | Необязательное; `true` — задача удалена (tombstone, хранится 90 дней) |
| `notified` | string\|null | Ключ (`yyyy-MM-ddTHH:mm`) дедлайна/повтора, по которому напоминание уже показано |
| `snoozeUntil` | string\|null | Локальное `yyyy-MM-ddTHH:mm:ss`; повторить напоминание в этот момент |
| `stateModified` | string | UTC; время изменения `notified`/`snoozeUntil` |

Все локальные времена — «настенные», без часового пояса.

## Текущий повтор регулярной задачи

1. `last` — последний повтор с моментом ≤ now. Если `last > doneUntil` — текущий повтор = `last` (просрочен; пропущенные более ранние схлопываются в него).
2. Иначе текущий повтор = первый повтор строго после `max(doneUntil, now)`.

«Выполнено» для регулярной задачи: `doneUntil = текущий повтор`.
При изменении правила повтора: `doneUntil = now`.

## Напоминание

Нужно, если задача не закрыта, срок (дедлайн / текущий повтор) ≤ now и
`notified != ключ срока` либо `snoozeUntil ≤ now`. При показе: `notified = ключ`, `snoozeUntil = null`.

## Слияние

По `id`. Поля содержимого берутся из версии с бо́льшим `modified`, поля напоминания
(`notified`, `snoozeUntil`) — из версии с бо́льшим `stateModified`. Задачи, которых нет у одной из сторон, добавляются.
Файлы-конфликты синхронизаторов (имя начинается с имени файла данных и содержит `conflict`) сливаются и удаляются.
Запись — через временный файл `<имя>.~tmp` и замену.
