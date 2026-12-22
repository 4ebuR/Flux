# База данных Flux (FluxDb)

Отдельная MSSQL. CADAS сюда не входит: здесь план целей и очередь Send/Check.

Поля и связи — этот файл. Именование таблиц без полей раньше было пробелом в документации: схема жила только в EF (`src/Flux.Domain/Entities`, миграции `src/Flux.Infrastructure.Persistence/Migrations`).

## Создание и миграции

```sql
CREATE DATABASE FluxDb;
```

```bash
dotnet tool restore
dotnet ef migrations add <Name> \
  --project src/Flux.Infrastructure.Persistence \
  --startup-project src/Flux.WorkerHost

dotnet ef database update \
  --project src/Flux.Infrastructure.Persistence \
  --startup-project src/Flux.WorkerHost
```

В Development миграции применяются при старте WorkerHost.

```json
{
  "ConnectionStrings": {
    "FluxDb": "Server=localhost;Database=FluxDb;Trusted_Connection=True;TrustServerCertificate=True"
  }
}
```

## Связи

```text
inbound_registry ──► business_goal ──► plan_step ──1:1──► giis_request
                          │                  │
                          │                  └── MethodName ──► giis_method
                          │
                          └── BatchId (пока без FK) ──► batch ──► batch_version
                                                              │
                                                              └── batch_lineage
                                                                  (parent version → child version)
```

Удаление везде `Restrict`, кроме `giis_request.PlanStepId` → `SetNull`.

Для LotLoad: одна цель (`GoalType = LotLoad`) → несколько `plan_step` (волна Get + волны SendBatch) → на каждый шаг один `giis_request`.

Пошаговый пример записей: [lotload-walkthrough.md](lotload-walkthrough.md).
Формула `IdempotencyKey` и смысл JSON: [payloads.md](payloads.md).

---

## Ключи и индексы

Сейчас на горячих таблицах (`business_goal`, `plan_step`, `giis_request`): **SeqId bigint IDENTITY clustered**, **Id uniqueidentifier NONCLUSTERED PK**. Дополнительно:

| Таблица | Индекс | Зачем |
|---|---|---|
| business_goal | Status | GoalProgress: Planning/Executing/Waiting |
| business_goal | SourceDocument | поиск по лоту |
| plan_step | BusinessGoalId | шаги цели |
| plan_step | WaveNumber, Status | волны |
| giis_request | Status, NextCheckAt | CheckWorker: due Check |
| giis_request | IdempotencyKey **unique** | не дублировать Send |
| giis_request | MessageId | найти по ответу ГИИС |
| giis_request | PlanStepId **unique** | 1:1 с шагом |
| giis_request_archive | SeqId PK clustered, Id unique | архив закрытых Send/Check |
| inbound_registry | PK (SourceSystem, ExternalId) | захват |
| inbound_registry | BusinessGoalId | |
| batch | SourceDocument | |
| batch_version | BatchId, IsCurrent, Inp **unique** | текущая версия и поиск ИНП |
| batch_lineage | PK + index ChildVersionId | |

### GUID vs int

Идентификатор **GUID — нормально**: CADAS уже отдаёт Guid (Task, лот, пакет), `index` в XML ГИИС = GUID пакета, `messageId` ГИИС = Guid. Менять бизнес-id на int не будем.

Плохая практика — не «индекс по guid вообще», а **кластерный** индекс по **случайному** GUID: вставки в середину страниц, фрагментация, тормоза через месяцы.

Правильнее (сделано в фазе 2):

- **SeqId** `bigint IDENTITY` — кластерный ключ, вставки в конец, удобно архивировать «с N по M»
- **Id** `uniqueidentifier` — NONCLUSTERED PK, внешние ссылки и XML
- индексы воркеров по **int/datetime** (Status, NextCheckAt) — это как раз «хорошие» индексы

Lookup по Guid (`GetById`) по nonclustered unique — обычная практика, не узкое место. Узкое место был бы clustered random Guid на `giis_request` при десятках тысяч Check.

---

## Архив

CheckWorker смотрит только `SentToProxy` / `Processing`. Как только транспорт терминальный (Success / PartialSuccess / Error / Stopped), ArchiveWorker переносит строку в `giis_request_archive` — не дожидаясь write-back цели.

`giis_request_archive` — копия полей `giis_request` + `ArchivedAt` + тот же **SeqId**. Перенос, не копирование: из `giis_request` строка удаляется.

`inbound_registry` **не** архивируем: защита от повторного захвата `T1`.

Цель и шаги: либо короткий TTL в основных таблицах для разбора, либо второй архив `business_goal_archive` тем же джобом. Минимум MVP — архив **giis_request** (как OutboxMessageArchive у бизнеса).

---

## Метки времени

`CreatedAt` и `UpdatedAt` — **уже два поля**, не одно. В старой версии docs они были в одной строке таблицы — из‑за этого казалось, что колонка одна.

Не делим дату и время на две колонки: `datetimeoffset` как раз «когда + зона». Нужны именно два момента: создание и последнее изменение.

---

---

## `business_goal`

Намерение поставщика (лот CADAS). Снимок входа в JSON.

| Поле | Тип | Ограничения | Смысл |
|---|---|---|---|
| Id | uniqueidentifier | PK NONCLUSTERED | Id цели |
| SeqId | bigint | IDENTITY, clustered unique | Вставки в конец |
| GoalType | nvarchar(64) | NOT NULL | Сейчас `LotLoad` |
| IsManual | bit | NOT NULL, по умолчанию 1 | Цель запущена с экрана. Поставщик пишет 0. Копируется на каждый её `giis_request` |
| TargetParamsJson | nvarchar(max) | NOT NULL | Снимок: пакеты, массы, родительский ИНП, BoxNumber/BoxDate |
| Status | int | NOT NULL, index | `BusinessGoalStatus` |
| BatchId | uniqueidentifier | NULL | Опциональная ссылка на `batch`. **FK в миграции нет** |
| SourceDocument | nvarchar(128) | NOT NULL, index | Внешний id (GUID лота / Task) |
| CreatedAt | datetimeoffset | NOT NULL | Когда создали (UTC) |
| UpdatedAt | datetimeoffset | NOT NULL | Когда меняли (UTC) |
| RowVersion | rowversion | NOT NULL | Оптимистическая блокировка |

**Status:** 0 Planning, 1 Executing, 2 Completed, 3 Failed, 4 Stopped, 5 Waiting (нет родительской ведомости).

---

## `plan_step`

Один вызов метода ГИИС в волне плана.

| Поле | Тип | Ограничения | Смысл |
|---|---|---|---|
| Id | uniqueidentifier | PK NONCLUSTERED | Id шага |
| SeqId | bigint | IDENTITY, clustered unique | Вставки в конец |
| BusinessGoalId | uniqueidentifier | NOT NULL, FK → business_goal, index | Чья цель |
| WaveNumber | int | NOT NULL, index | Волна (шаги одной волны параллельны) |
| MethodName | nvarchar(64) | NOT NULL | `SendGetBatch`, `SendBatch`, … Каталог `giis_method` |
| PlannedParamsJson | nvarchar(max) | NOT NULL | Бизнес-параметры до Send (пакеты, index, parent ИНП) |
| ObservedResultJson | nvarchar(max) | NULL | Факт после Check (`success[]` / `failure[]`) |
| GiisRequestId | uniqueidentifier | NULL | Дубль связи 1:1. **FK на этой стороне нет** — FK на `giis_request.PlanStepId` |
| Status | int | NOT NULL, index | `PlanStepStatus` |
| CreatedAt | datetimeoffset | NOT NULL | Когда создали (UTC) |
| UpdatedAt | datetimeoffset | NOT NULL | Когда меняли (UTC) |
| RowVersion | rowversion | NOT NULL | Блокировка |

**Status:** 0 Planned, 1 Dispatched, 2 Completed, 3 PartialSuccess, 4 Failed, 5 Skipped.

---

## `giis_request`

Транспорт одной пары Send/Check.

| Поле | Тип | Ограничения | Смысл |
|---|---|---|---|
| Id | uniqueidentifier | PK NONCLUSTERED | Id запроса |
| SeqId | bigint | IDENTITY, clustered unique | Вставки в конец, ключ архива |
| MethodName | nvarchar(64) | NOT NULL | Имя **Send**-метода (Check выводится парой) |
| SourceDocument | nvarchar(128) | NOT NULL | Документ поставщика (часть ключа) |
| RequestId | nvarchar(128) | NOT NULL | Id запроса (часть ключа) |
| IdempotencyKey | nvarchar(256) | NOT NULL, unique | `{GoalType}\|{SourceDocument}\|{MethodName}\|{RequestId}` — см. [payloads.md](payloads.md) |
| MessageId | uniqueidentifier | NULL, index | messageId от ГИИС после Send |
| GiisStatus | nvarchar(16) | NULL | Сырой статус: ACCEPTED, PROCESSING, PREPARED |
| Status | int | NOT NULL, index | `GiisRequestStatus` |
| SendRequestXml | xml | NULL | Audit исходящего SOAP |
| SendResponseXml | xml | NULL | Ответ Send |
| CheckResponseXml | xml | NULL | Последний ответ Check |
| CheckAttemptCount | int | NOT NULL | Число **Check**, не Send. Лимит 100 (`GiisCheckPolicy`) |
| CheckDelaySeconds | int | NOT NULL | Последняя посчитанная задержка Check (диагностика) |
| NextCheckAt | datetimeoffset | NULL, index | Когда CheckWorker может бить снова |
| IsMutating | bit | NOT NULL | Копия флага метода |
| IsManual | bit | NOT NULL, по умолчанию 1 | Копия признака цели: экран или поставщик. Архив хранит то же поле |
| ErrorCode | nvarchar(64) | NULL | Код ошибки |
| ErrorInfoJson | nvarchar(max) | NULL | Детали ошибки |
| PlanStepId | uniqueidentifier | NULL, unique (если не NULL), FK → plan_step ON DELETE SET NULL | Шаг-владелец |
| CreatedAt | datetimeoffset | NOT NULL | Создание; TTL Check = 24 ч отсюда |
| UpdatedAt | datetimeoffset | NOT NULL | Последнее изменение (UTC) |
| RowVersion | rowversion | NOT NULL | Блокировка Sender/Check |

Колонка в первой миграции называлась `RetryCount`; переименована в `CheckAttemptCount`.

**Status:** 0 New, 1 SentToProxy, 2 Processing, 3 Success, 4 PartialSuccess, 5 Error, 6 Stopped.

CheckWorker берёт `Status IN (SentToProxy, Processing)` и `NextCheckAt <= now`.

Терминальные Success / PartialSuccess / Error / Stopped переносит ArchiveWorker в `giis_request_archive` (тот же SeqId + ArchivedAt), строка из `giis_request` удаляется.

---

## `giis_request_archive`

Копия полей `giis_request` без `RowVersion`, плюс `ArchivedAt`. PK = **SeqId** (clustered, не IDENTITY: значение с операционной строки). `inbound_registry` не архивируем.

---

## `giis_request_error`

Сбои одного `giis_request`. Успешный Send и успешный Check сюда не пишутся. Ожидание `ACCEPTED` / `PROCESSING` тоже не пишется. Строка только добавляется.

Внешнего ключа на `giis_request` нет: ArchiveWorker удаляет операционную строку, а `GiisRequestId` остаётся тем же в архиве. История карточки читается и после переноса.

| Поле | Тип | Ограничения | Смысл |
|---|---|---|---|
| Id | uniqueidentifier | PK NONCLUSTERED | Идентификатор строки |
| SeqId | bigint | IDENTITY, clustered unique | Порядок вставки |
| GiisRequestId | uniqueidentifier | NOT NULL, индекс вместе с AttemptNo | REQ. Без FK |
| AttemptNo | int | NOT NULL, unique (`GiisRequestId`, `AttemptNo`) | Номер сбоя внутри запроса, с 1 |
| Kind | int | NOT NULL | 0 Send, 1 Check |
| CreatedAt | datetimeoffset | NOT NULL | Когда сбой записан (UTC) |
| Status | int | NOT NULL | `GiisRequestStatus` в момент сбоя |
| GiisStatus | nvarchar(16) | NULL | Сырой статус ГИИС, если был |
| ErrorCode | nvarchar(64) | NULL | Код |
| Message | nvarchar(1000) | NULL | Текст для карточки |
| MessageId | uniqueidentifier | NULL | messageId, если к этой попытке он уже был |

На карточке список — эти строки. Если запрос потом дошёл до Success, строка успеха берётся из самого `giis_request`, в эту таблицу она не копируется.

---

## `inbound_registry`

Идемпотентность захвата задачи из CADAS.

| Поле | Тип | Ограничения | Смысл |
|---|---|---|---|
| SourceSystem | nvarchar(32) | PK (составной) | Например `CADAS` |
| ExternalId | nvarchar(128) | PK (составной) | Сейчас TaskGuid / LotGuid |
| BusinessGoalId | uniqueidentifier | NOT NULL, FK → business_goal, index | Созданная цель |
| ClaimedAt | datetimeoffset | NOT NULL | Момент захвата |

Повторный poll с тем же ключом новую цель не создаёт.

**План до фазы 4:** PK `(SourceSystem, GoalType, ExternalId)` — один лот, разные типы целей.

---

## `giis_method`

Справочник методов и лимитов пачки. Seed в миграции.

| Поле | Тип | Ограничения | Смысл |
|---|---|---|---|
| MethodName | nvarchar(64) | PK | Имя метода |
| IsMutating | bit | NOT NULL | SendBatch да, Check/Get нет |
| MaxObjects | int | NULL | Макс. объектов в одном Send |
| MaxXmlSize | int | NULL | Потолок XML, символы |
| ConstraintsJson | nvarchar(max) | NOT NULL | Прочее: множитель 20000, CTM |

Seed LotLoad: `SendBatch` и `SendGetBatch` — `MaxObjects` = **50**; `CheckBatch` / `CheckGetBatch` — без лимита объектов. `SendBatchEdit` и `SendBatchReclassification` — `IsMutating` = 1, `MaxObjects` = **100**, `MaxXmlSize` = 524000. Их Check — без лимита объектов. Миграция `AddBatchEditAndReclassificationMethods`.

`50` — как `SendBatchPackSize` в проекте алмазов. Легаси LoadLot режет SendBatch по `PositionsBatchSize` (сейчас 30). Для LotLoad observed-гейт по-прежнему один родительский UIN в шаге; 50 — потолок каталога, не «обязательно пачка». Лимит Check (100 попыток) к пачке Send не относится.

---

## `batch`

Стабильный id партии на всю историю ИНП.

| Поле | Тип | Ограничения | Смысл |
|---|---|---|---|
| Id | uniqueidentifier | PK | Id партии во Flux |
| SourceDocument | nvarchar(128) | NOT NULL, index | Документ CADAS |
| CreatedAt | datetimeoffset | NOT NULL | UTC |

---

## `batch_version`

Одна версия = один ИНП.

| Поле | Тип | Ограничения | Смысл |
|---|---|---|---|
| Id | uniqueidentifier | PK | Id версии |
| BatchId | uniqueidentifier | NOT NULL, FK → batch | Партия |
| Inp | nvarchar(64) | NOT NULL, unique | ИНП ГИИС |
| Weight | decimal(18,6) | NOT NULL | Масса, карат |
| IsCurrent | bit | NOT NULL, index | Текущая для Planner |
| ProducedByStepId | uniqueidentifier | NULL | Шаг, породивший версию. **NULL = внешний родитель** (ведомость алмазов, `RoughBox.DmdkCode`) |
| CharacteristicsJson | nvarchar(max) | NULL | OKPD2 и т.п. |
| FetchedAt | datetimeoffset | NOT NULL | Когда зафиксировали |

---

## `batch_lineage`

Родительская версия → дочерняя (`parentList` LoadLot).

| Поле | Тип | Ограничения | Смысл |
|---|---|---|---|
| ParentVersionId | uniqueidentifier | PK, FK → batch_version | Родитель (ведомость) |
| ChildVersionId | uniqueidentifier | PK, FK → batch_version, index | Потомок (пакет бриллианта) |

---

## Планируемые правки (до фазы 4)

1. `inbound_registry` PK: добавить `GoalType`.
2. Check-политика уже в коде (`GiisCheckPolicy`); колонка `CheckAttemptCount` — миграция `RenameRetryCountToCheckAttemptCount`. Интервала 120 с нет.
3. SeqId clustered + `giis_request_archive` — сделано в фазе 2.
4. При большом снимке лота — `goal_item`.
5. FK `business_goal.BatchId` → `batch`; убрать дубль `plan_step.GiisRequestId`.
