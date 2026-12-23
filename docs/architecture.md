# Flux — архитектура платформы

**Статус:** контракт разработки (v1)  
**Заказчик:** бизнес-владелец интеграции CADAS ↔ ГИИС ДМДК  
**Первый поставщик задач:** CADAS  
**Первая цель:** LotLoad (замена консоли LoadLot)

Этот документ — источник истины по архитектуре. Длинный черновик `~/work/FluxArch.md` — ранний набросок платформы; при расхождении он **не действует**. Не копировать его в `docs/`.

---

## 1. Замысел

Flux — **платформа оркестрации интеграции с ГИИС ДМДК**.

Поставщик бизнес-задач (сегодня CADAS, завтра другая система) отдаёт намерение. Flux строит план шагов ГИИС, гарантированно исполняет Send/Check, интерпретирует ответы и возвращает поставщику результат.

Flux **не** учётная система, **не** операторский REPL и **не** клиент ГИИС общего назначения. Подпись XML, CryptoPro и канал до Гознака — зона ProxyService.

Одна и та же архитектура должна принять LotLoad сейчас и другую цель позже, без переписывания ядра. Какая цель будет следующей — решает заказчик после cutover LoadLot.

```text
Поставщик задач (CADAS / другой)
        │  задача
        ▼
┌──────────────────────────────────┐
│              Flux                │
│  захват → план → Send/Check →    │
│  интерпретация → результат       │
│  состояние только в FluxDb       │
└──────────────────────────────────┘
        │  SOAP + SecretKey
        ▼
   ProxyService  →  ГИИС ДМДК
        │
        ▼
Поставщик задач ← ИНП / ошибка / статус
```

---

## 2. Границы ответственности

| Система | Отвечает за | Не отвечает за |
|---|---|---|
| **CADAS** (и аналоги) | Производственные данные, жизненный цикл задачи у себя, мастер камня/лота/ведомости | Очередь SOAP, retry Check, идемпотентность Send |
| **Flux** | Захват задачи, план, транспорт, разбор Check, audit XML, возврат результата | Подпись, CryptoPro, схема учёта CADAS |
| **ProxyService** | SOAP, подпись, канал до ГИИС | Бизнес-план «что слать» |
| **ГИИС** | Государственный учёт партий | Статусы задач CADAS |

Инварианты:

- Состояние оркестрации живёт **только в FluxDb**. Рестарт WorkerHost не теряет работу и не дублирует Send.
- Ответ Check — единственный источник истины о результате операции ГИИС.
- Поставщик не обязан понимать методы ГИИС. Он отдаёт цель и забирает бизнес-результат.

---

## 3. Три слоя модульности

Универсальность — не «один XML на все камни». Универсальность — стабильное ядро плюс сменные модули.

```text
┌─────────────────────────────────────────────────────────┐
│  Application / Domain  (ядро, не меняется от цели)      │
│  BusinessGoal · PlanStep · GiisRequest · GoalRunner      │
│  IGoalPlanner · ITaskSource · IResultSink               │
└─────────────────────────────────────────────────────────┘
          │                         │
          ▼                         ▼
┌─────────────────────┐   ┌─────────────────────────────┐
│ Planner цели        │   │ Адаптер поставщика          │
│ LotLoadPlanner      │   │ CadasDiamondLotAdapter      │
│ DuplicateSearch     │   │                             │
└─────────────────────┘   └─────────────────────────────┘
          │
          ▼
┌─────────────────────────────────────────────────────────┐
│  GIIS Integration                                       │
│  SOAP-транспорт  +  адаптеры методов (SendBatch, …)     │
└─────────────────────────────────────────────────────────┘
```

| Слой | Когда меняется |
|---|---|
| Ядро | Почти никогда. Новый тип цели не трогает workers и `giis_request`. |
| Planner цели | LotLoad и поиск дубликатов (чтение ГИИС; поиск дубликатов ещё читает `DmdkCode` пакета по целому `Number`, в CADAS не пишет). Другой тип — когда заказчик поставит его в очередь. |
| Адаптер поставщика | Новый источник задач или новый тип сущности CADAS. |
| Адаптер метода ГИИС | Новый SOAP-метод или другой XML (бриллиант vs бокс алмазов). |

---

## 4. Принципы (обязательные)

1. **AP-Goal ≠ Request.** Одна цель — много шагов и много SOAP-вызовов.
2. **AP-Check is truth.** Успех только после терминального Check (`PREPARED` + разбор `success[]` / `failure[]`).
3. **AP-Idempotent Send.** Повторный Send той же операции запрещён, если уже есть `messageId`.
4. **AP-PartialSuccess.** Успешные `index` не переотправляются. Перед новой волной по `failure[]` LotLoad читает детей ведомости: один номер — берём его ИНП, номера нет — SendBatch только этого index, номер несколько раз — не регистрируем.
5. **AP-Snapshot.** План строится по снимку задачи на момент захвата, не по «живому» CADAS на каждом Send.
6. **AP-No CADAS schema.** Flux не меняет схему CADAS без явной команды заказчика.
7. **AP-No sign.** Flux не подписывает XML и не ходит в ГИИС в обход ProxyService.
8. **AP-Stateless workers.** Worker не хранит состояние между тиками. Всё в БД.
9. **AP-Planner owns business.** Worker не решает, хватает ли массы и какой метод звать.
10. **AP-XML in adapter.** XML собирает адаптер метода из бизнес-параметров шага. Sender только отправляет.
11. **AP-Supplier ports.** Домен не знает таблиц CADAS. Имена `DiamondLot` живут в Infrastructure.
12. **AP-Empirical GIIS.** Ограничения методов (`MaxObjects`, множитель массы 20000, quirks XML) хранятся в `giis_method` и адаптерах, не размазаны по Planner.

---

## 5. Цикл выполнения цели

```text
Inbound          захватить задачу поставщика (идемпотентно)
   │
   ▼
Snapshot         зафиксировать вход (пакеты, массы, родительский ИНП)
   │
   ▼
Planner          гейты → волны PlanStep (метод + бизнес-параметры)
   │
   ▼
Sender           адаптер → XML → Send → messageId в giis_request
   │
   ▼
Check            опрос Check до терминального ответа
   │
   ▼
Observe          разобрать success[] / failure[] → ObservedResult
   │
   ▼
Replan           failure → дети ведомости; один номер → ИНП; нет номера → SendBatch этого index
   │
   ▼
Outbound         вернуть поставщику ИНП / ошибку / финальный статус
```

Любой процесс продолжается после аварии с того шага, который записан в FluxDb.

### Гейты планировщика

Гейт — бизнес-проверка **до** мутации ГИИС. Два разных источника истины нельзя схлопывать в один вызов.

| Гейт | Источник | Пример LotLoad |
|---|---|---|
| **Predecessor** | Поставщик задач | Родительская ведомость загружена: есть `DmdkCode` у бокса (`Boxes4BA` / `RoughBox`) |
| **Observed** | ГИИС (`SendGetBatch` / `CheckGetBatch`) | У родителя достаточно остатка массы |

Если Predecessor не пройден — это **ожидание внешней работы**, не Error.

Легаси LoadLot ставил `SetError` с текстом ACTION, оператор бриллиантов вручную писал представителю алмазов, тот грузил ведомость и просил повторить утилиту. Flux этот контур замыкает сам.

```text
нет DmdkCode у бокса {BoxNumber} {BoxDate}
        │
        ▼
BusinessGoal = Waiting
        │
        ├─► письмо представителю алмазов (один раз на бокс)
        ├─► CADAS: статус ожидания (не IsInError)
        └─► GoalProgress периодически читает Boxes4BA
                │
                ▼
        DmdkCode появился → Waiting снимается, план идёт дальше
        человеку «повтори LoadLot» говорить не нужно
```

Правила уведомления:

- Канал MVP: **email** на адрес из конфигурации (`Notifications:ParentMissing:To`) — почта представителя алмазов. Тема/тело: лот, `{BoxNumber}`, `{BoxDate}`, «родительская ведомость не загружена в ГИИС».
- **Один раз на ключ** `(BoxNumber, BoxDate)`, пока бокс не загружен. Десять лотов на одну ведомость — одно письмо, не десять. Напоминание — не чаще чем раз в N часов (конфиг, по умолчанию 24).
- Триггер продолжения — **появление `DmdkCode` в CADAS**, не письмо в ответ и не ручной перезапуск.
- `Failed` / `IsInError` на этом гейте **запрещены**: ошибка = «сделать нельзя», ожидание = «сделает алмазная смена».

Видимость в CADAS: отдельный TaskState ожидания (предложение **1011** WaitingForParent, значение в справочнике, не смена схемы). Flux при этом сам держит цель в `Waiting` и сам резюмит — CADAS-статус нужен людям в привычном списке задач. Если новый код состояния в CADAS согласовать нельзя к MVP — CADAS остаётся на `1010`, сигнал людям только письмом; резюм всё равно из FluxDb.

Если Observed не пройден после допустимой корректировки used-weight — цель Failed, результат уходит поставщику.

---

## 6. Модель данных FluxDb

Отдельная БД. CADAS не является очередью SOAP.

Поля, типы, PK/FK, индексы и архив: [database.md](database.md).  
Проход LotLoad по полям: [lotload-walkthrough.md](lotload-walkthrough.md).  
JSON, IdempotencyKey, настройки: [payloads.md](payloads.md).

| Таблица | Роль |
|---|---|
| `business_goal` | Намерение. Тип цели, снимок входа (`TargetParamsJson`), статус |
| `plan_step` | Один вызов метода ГИИС в волне. `PlannedParamsJson` / `ObservedResultJson` |
| `giis_request` | Транспорт: XML send/check, `messageId`, Check-backoff, идемпотентность Send |
| `giis_request_archive` | Перенос терминальных Send/Check (тот же SeqId + ArchivedAt) |
| `giis_request_error` | Сбои Send/Check этого запроса. Успех не пишется. Архив строки не забирает |
| `batch` / `batch_version` / `batch_lineage` | История ИНП и связь родитель → потомок |
| `inbound_registry` | Идемпотентность захвата |
| `giis_method` | Каталог методов и лимитов |

### Уточнения к текущей схеме (сделать в фазе LotLoad)

1. **Ключ inbound.** Сейчас `(SourceSystem, ExternalId)`. Нужно `(SourceSystem, GoalType, ExternalId)`: один лот со временем может породить несколько целей.
2. **Снимок.** Для MVP допустим полный состав лота в `business_goal.TargetParamsJson`. Если JSON станет тяжёлым — вынести объекты в `goal_item`.
3. **Внешний родитель.** `BatchVersion` с `ProducedByStepId = null` — нормальный случай LotLoad (ИНП ведомости алмазов уже существует).
4. **Check.** После Send — backoff `GiisCheckPolicy` (5→10→20→40→300 с + jitter 5–10%). Лимит 100 Check или 24 ч → Failed. `PREPARED` закрывает этот `messageId`. Send без `messageId` — не больше 10 попыток на строку, затем Error. Send при `messageId` не повторяется. Интервала 120 с нет.

---

## 7. Контракт с поставщиком задач

Порты ядра (имена CADAS — только в реализации):

```text
ITaskSource          GetReadyTasks(goalType) → кандидаты
IResultSink          Publish(goalResult)     → ИНП и статус задачи
INotificationSink    Notify(event)           → письмо оператору / алмазам
```

`INotificationSink` — порт ядра, не SMTP внутри Planner. Реализация MVP: email.

Для CADAS + LotLoad:

**Вход (чтение)**

- `Tasks` type DiamondLot, state `1010`, `IsInError = 0`
- `CadasDiamondLot`, `CadasDiamonds` (производственный состав)
- Родительская ведомость: номер/дата пакета → `Boxes4BA` / `RoughBox.DmdkCode`

**Выход (запись, overlay учёта ДМДК, без смены схемы)**

- Строка `DiamondLot` (родительский ИНП)
- Строки `DiamondPacket` (состав, который ждёт остальной CADAS)
- `DiamondPacket.DmdkCode` + sync Finished
- `Tasks`: Finished или Error

**Не зеркалим в MVP** промежуточные `1020 / 1030 / 1040`. Ход задачи виден на экране **Задачи** (`/`): этапы считаются из цели, снимка и шагов и раскрываются строками той же таблицы. Колонка этапа — результат, не описание. `REQ` открывает карточку запроса на этом экране. Неиспользованный этап после решения — «Пропущен» с причиной. Если тик LotLoad падает, Planner пишет текст исключения в `lastError` и имя этапа в `failedStage`, цель остаётся `Executing`. Экран показывает эту причину в строке задачи и на этапе. В CADAS `LastError` / `IsInError` этот сбой пока не пишется. Зеркало статусов в CADAS — отдельная цель.

Захват пишет в снимок `diamondFoundCount` и `diamondSkippedStateCount`. Камни `DiamondState = 100` в пакеты не входят. Если после отбора пакетов нет, цель **Failed**: «Пакеты не найдены.» либо «Пакеты не найдены: все камни в статусе 100.» с числом. Пустой снимок успехом не закрывается. Если пакеты есть и у всех уже ИНП, регистрация пропускается, это не ошибка. Отказ «пакеты не найдены» в CADAS пока не пишется: `holdWriteBack`.

**Не меняем** мастер `CadasDiamonds.RoughDiamondWeight` «тихо» при нехватке массы в ГИИС. Скорректированный used-weight живёт в снимке и в `DiamondPacket.UsedWeight`. Если CADAS обязан хранить ту же цифру на камне — это явный пункт Outbound, не побочный эффект.

---

## 8. Транспорт ГИИС

Не WCF. Ручной SOAP/`HttpClient`, как в рабочем алмазном клиенте: тот же ProxyService, `SecretKey`, namespace `exchange/3.0`.

Ядро видит только:

```text
IGiisProxyClient.Send(method, xml)  → messageId
IGiisProxyClient.Check(method, id)  → status, success[], failure[], xml
```

Адаптер метода:

- знает XML конкретной операции (`SendBatch` бриллианта ≠ `SendBatch` бокса алмазов);
- кладёт стабильный `index` = GUID объекта поставщика;
- парсит quirks: `PREPARED` со вложенным `<result>`, `Message not found` как pending, `ValidateXML` как fatal.

Эмпирика, обязательная в адаптере:

- масса ГИИС = карат × **20000**, `uom = CTM`;
- лимит объектов — `giis_method.MaxObjects` (**50** для `SendBatch` и `SendGetBatch`; LoadLot сейчас `PositionsBatchSize = 30` на SendBatch — число SOAP-пачек на том же лоте будет другим, ИНП пакетов — те же; **100** для `SendBatchEdit` и `SendBatchReclassification`);
- не отправлять `<virtual>false</virtual>`.

Audit: сырой XML Send и Check в `giis_request`.

Каждый вызов ГИИС — **пара** `Send…` + `Check…` (`SendBatch`/`CheckBatch`, `SendGetBatch`/`CheckGetBatch`, `SendGetBatchHierarchy`/`CheckGetBatchHierarchy`, `SendBatchEdit`/`CheckBatchEdit`, `SendBatchReclassification`/`CheckBatchReclassification`). Отдельного метода `GetBatch` нет.

### Политика Check (не Send)

Интервал 120 с из методички ГИИС **не используется**.

После успешного Send ставится `NextCheckAt`. Счётчик `CheckAttemptCount` растёт только когда выполнен Check (в том числе pending). **Send повторно не шлём**, если уже есть `messageId`.

| Следующая попытка Check | Базовая задержка |
|---|---|
| 1 | 5 с |
| 2 | 10 с |
| 3 | 20 с |
| 4 | 40 с |
| 5+ | 300 с (потолок) |

К базе добавляется случайный разброс **5–10%**, чтобы пачки запросов не били ГИИС в одну секунду.

Стоп (запрос **Failed**, не Stopped):

- `CheckAttemptCount >= 100`, или
- прошло **24 часа** с `giis_request.CreatedAt`

Константы и расчёт — `GiisCheckPolicy`. Last delay для диагностики пишется в `CheckDelaySeconds` (не конфиг «120»).

---

## 9. Первая цель: LotLoad

Замена консоли LoadLot. Сценарий подтверждён кодом легаси (`LoadLot.md`).

### Что делает легаси

1. `1010` → найти лот CADAS, найти родительскую ведомость, проставить `DiamondLot.DmdkCode`, `1020`
2. `1020` → собрать пакеты, проверить массу vs ГИИС, `SendGetBatch`, создать `DiamondPacket`, `1030`
3. `1030` → `SendBatch` пачками, `1040`
4. Check сообщений → ИНП на пакет
5. Все пакеты с ИНП → Task Finished

### Как это ложится на Flux

| Шаг LoadLot | В Flux |
|---|---|
| Цикл `while(true)` + состояния 1010…1040 | Workers + статусы `business_goal` / `plan_step` / `giis_request` |
| `Messages` / `ObjectsInMessages` | `giis_request` + `index` в XML |
| Поиск родителя `GetBoxes4BA` | Predecessor gate в `LotLoadPlanner` |
| `GetBatchFromGIIs` | Observed gate: шаг `SendGetBatch` / `CheckGetBatch` |
| Корректировка used-weight | Расчёт в Planner, в снимок, не в мастер CADAS |
| `GetDiamondPacketBatch` | Адаптер `SendBatch` для TREATED_GEMSTONES |
| `ProcessDiamondPacketMessage` | CheckWorker + Observe; **все** success и **все** failure |
| `FinishStep` | Outbound: ИНП + Finished/Error |

XML пакета (как в LoadLot, не менять семантику):

- `type = GEMSTONE`, `subType = TREATED_GEMSTONES`, `phase = GEMS_TREATMENT`
- `index = DiamondPacketGUID`
- `weight` = масса бриллианта × 20000
- `Item.weightRaw` = использованная масса сырья × 20000
- `parentList.UIN_INP` = ИНП ведомости алмазов
- `parentList.weight` / `weightRaw` — как в легаси

### Улучшения относительно LoadLot (осознанные)

1. Нет родителя → `Waiting` + письмо алмазам + автопродолжение, не Error и не ручной повтор LoadLot.
2. PartialSuccess обрабатывает **весь** `success[]` и **весь** `failure[]` (легаси после первой failure выходит из разбора).
3. Рестарт не теряет `messageId` и не шлёт дубль Send.
4. Нет бага FinishStep, где успех логируется как ERROR.
5. Дубликаты родительского бокса: как легаси, берём `DmdkCode` с максимальным значением и **пишем выбор в снимок**.

---

## 10. Следующая цель

После cutover LoadLot заказчик выбирает следующий Planner. До этого другие планеры в план и roadmap не входят.

Связь бриллиантов с алмазами пока — **контракт данных CADAS**: `RoughBox.DmdkCode`. LotLoad читает родителя там; ядро об этом не знает.

---

## 11. Состав solution

```text
src/
  Flux.Domain                         сущности и статусы
  Flux.Application                    порты, GoalRunner, IGoalPlanner
  Flux.Infrastructure.Persistence     EF Core, FluxDb
  Flux.Infrastructure.Giis            SOAP, адаптеры методов
  Flux.Infrastructure.Cadas           ITaskSource / IResultSink для CADAS; DiamondPacket — CadasDiamondPacket
  Flux.WorkerHost                     Inbound, ParentWatch, Planner tick, Sender, Check, Archive, Outbound, Health
tests/
  Flux.UnitTests                      Planner, разбор Check, идемпотентность
  Flux.IntegrationTests               ProxyService debug + тестовый CADAS
```

Workers:

| Worker | Читает | Делает |
|---|---|---|
| Inbound | поставщик | создаёт `business_goal` + snapshot + inbound_registry |
| GoalProgress | цели Planning/Executing типов с `IGoalPlanner` | вызывает Planner, закрывает цель |
| Sender | `giis_request = New` без `messageId` | адаптер → XML → Send, пишет `messageId` |
| Check | `giis_request` с `messageId` и due `NextCheckAt` | Check, XML, терминальный статус, ObservedResultJson; закрывает GiisQuery |
| Archive | терминальные `giis_request` | перенос в `giis_request_archive` |
| Inbound | CADAS 1010 | `business_goal` + snapshot + inbound_registry, при необходимости Waiting |
| ParentWatch | цели Waiting | появился DmdkCode → Planning |
| Outbound | завершённые цели без write-back | `IResultSink` |
| Health | — | ProxyService Health, лог |

XML **не** собирается в Sender: Sender берёт payload у адаптера по `PlanStep.PlannedParamsJson`.

GoalProgress отбирает Planning/Executing только тех `GoalType`, для которых зарегистрирован `IGoalPlanner`. Сейчас это LotLoad. GiisQuery планировщика не имеет: CheckWorker и SenderWorker закрывают цель, когда запрос терминальный. Success → Completed, PartialSuccess или Error → Failed, Stopped → Stopped. На тике CheckWorker закрывает уже законченные GiisQuery, которые остались Executing. DuplicateSearch идёт своим worker и в окно GoalProgress не попадает.

---

## 12. Не в этой архитектуре (пока)

- Карточка пакетов и ведомости на экране задач. Счётчики и фильтры задач.
- Flux как REPL
- Смена схемы CADAS
- Прямой CADAS → Flux API (MVP = poll)
- Другие Planner — не в плане, пока заказчик не выберет следующий после LotLoad

---

## 13. Решения, которые заказчик принимает в этом документе

| # | Решение | Рекомендация |
|---|---|---|
| R1 | Flux — платформа, CADAS — первый поставщик | Да |
| R2 | MVP = LotLoad, cutover вместо консоли | Да |
| R3 | Промежуточные 1020/1030/1040 не зеркалим | Да, в MVP |
| R4 | Нет родителя → Waiting + письмо на почту алмазов + автопродолжить, когда появится DmdkCode | Да |
| R4a | CADAS TaskState ожидания (предл. 1011), не IsInError | Да, если справочник состояний можно расширить |
| R5 | Не переписывать мастер `RoughDiamondWeight` | Да, used-weight в снимке и `DiamondPacket` |
| R6 | Транспорт — SOAP HttpClient, не WCF | Да |
| R7 | Overlay `DiamondLot` / `DiamondPacket` в CADAS писать | Да, иначе сломается остальной CADAS |
| R8 | Следующий Planner после LotLoad не планируем заранее | Да |
| R9 | Check: 5/10/20/40/300 с + jitter 5–10%, лимит 100 попыток или 24 ч → Failed. Не Send. Без 120 с | Да |
| R10 | Архив терминальных `giis_request` (перенос в `giis_request_archive`, не копия) | **Принято** |
| R11 | SeqId bigint clustered; Guid — unique nonclustered | **Принято** |
| R12 | `IdempotencyKey` = `{GoalType}\|{SourceDocument}\|{MethodName}\|{RequestId}`; RequestId = состав операции, не PlanStepId | Да |
| R13 | `SendBatch` и `SendGetBatch`: `MaxObjects` = 50 (не 100 / не 1; LoadLot SendBatch сейчас 30) | **Принято** |
| R14 | Живой Health/GetBatch фазы 2 — только на закрытом контуре; в открытой среде не требуем URL/UIN/секрет | **Принято** |

JSON-поля, ключ Send и что в appsettings: [payloads.md](payloads.md).

Отклонение от таблицы — смена контракта, фиксируется в этом файле до начала фазы.
