# JSON-поля, IdempotencyKey, настройки

Зачем в таблицах `nvarchar(max)` с JSON, как собирается ключ Send, и что живёт в `appsettings`, а что нет.

Typed C# DTO всё равно есть в коде. JSON — форма хранения, не «логика в строке».

Сериализация — `FluxJson` (`JavaScriptEncoder.UnsafeRelaxedJsonEscaping`). Наименование и номер пакета хранятся кириллицей. Кодировщик по умолчанию заменяет «К» на `\u041A`, так не писать.

---

## IdempotencyKey

Два разных ключа, их нельзя смешивать:

| Ключ | Таблица | Защищает от |
|---|---|---|
| `(SourceSystem, ExternalId)` | `inbound_registry` | повторный захват той же задачи CADAS |
| `IdempotencyKey` | `giis_request` UNIQUE | второй **Send** той же операции в ГИИС |

`IdempotencyKey` **не** равен `PlanStep.Id`. Иначе баг планировщика с двумя шагами на те же пакеты спокойно сделает два Send.

Формула:

```text
IdempotencyKey = {GoalType}|{SourceDocument}|{MethodName}|{RequestId}
```

| Часть | LotLoad | Зачем |
|---|---|---|
| GoalType | `LotLoad` | тот же лот, другая цель в будущем — другой ключ |
| SourceDocument | TaskGuid (`T1`) | стабильный id поставщика |
| MethodName | `SendGetBatch`, `SendBatch` или `SendGetBatchHierarchy` | Get, Batch и проверка номера — разные операции |
| RequestId | см. ниже | **что** отправляем, не номер волны |

`RequestId`:

| Метод | RequestId | Пример |
|---|---|---|
| SendGetBatch | `uin:{ИНП}` или `setId:{значение}` | `uin:UIN_PARENT` |
| SendGetBatchHierarchy | `child:{ИНП}:{page}` или `parent:{ИНП}:{page}` | `child:UIN_PARENT:1` |
| SendBatch | `packets:{sha256(GUID пакетов, сортировка, через запятую)}` | `packets:a1b2…` (64 hex) |

Хэш нужен, чтобы ключ влез в `nvarchar(256)` при большой пачке. Состав пачки в `PlannedParamsJson` всё равно лежит открытым. LotLoad сейчас пишет `uin` для чтения ведомости и `child` со страницей для проверки номера. `setId` и `parent` — тот же слот, когда такой вызов появится. Номер страницы в ключе иерархии обязателен: без него вторая страница совпадёт с первой.

Примеры для walkthrough:

```text
LotLoad|T1|SendGetBatch|uin:UIN_PARENT
LotLoad|T1|SendGetBatchHierarchy|child:UIN_PARENT:1
LotLoad|T1|SendBatch|packets:{sha256("P1,P2")}
LotLoad|T1|SendBatch|packets:{sha256("P2")}     ← повтор только пакета, которого нет среди детей
```

Повторная вставка того же ключа → unique violation → воркер берёт **уже существующую** строку (`messageId` если Send уже ушёл). `Guid.NewGuid()` в ключе запрещён: коллизий не будет и защиты тоже.

Check отдельного ключа не имеет: это продолжение того же `giis_request`.

Send без `messageId` повторяется не больше 10 раз на этой строке (`GiisSendPolicy`), затем статус `Error`. Новый вызов — новая строка `giis_request`. `PREPARED` закрывает Check этого `messageId`. `pages = 0` и `size = 0` — `Error` с текстом «Партия не найдена, либо выведена из оборота», следующий Check не ставится. `Message not found` при уже выданном `messageId` остаётся ожиданием, пока не придёт `PREPARED` либо не кончится лимит Check. Оператор может поставить `Stopped` кнопкой «Остановить», пока запрос ещё `New`, `SentToProxy` или `Processing`. Тогда и шаг плана становится `Failed`, чтобы поиск дубликатов не ждал его бесконечно.

Колонки `SourceDocument` и `RequestId` на `giis_request` — разборные части того же ключа (поиск, диагностика). Сам UNIQUE — на полной строке `IdempotencyKey`.

После архива ключ исчезает из горячей таблицы. Повторный Send того же лота всё равно закрыт `inbound_registry`.

---

## Зачем JSON, а не колонки

Форма данных **разная у разных методов и целей**. GetBatch — один UIN. SendBatch — список камней. Следующая цель (когда заказчик выберет) — другой снимок. Колонка `Packet1Guid`, `Packet2Guid` не взлетит.

JSON пишем на границе Planner → БД. Читаем в типизированный record. XML из JSON собирает **адаптер**, не Sender и не SQL.

### `business_goal.TargetParamsJson` — снимок задачи

Пишет Inbound (захват), дополняет GoalProgress (появился родитель, GUID пакетов, used-weight после Get).

Planner **не** перечитывает состав лота из CADAS на каждый Send. Истина состава — этот снимок (`AP-Snapshot`).

```json
{
  "taskGuid": "T1",
  "lotGuid": "L1",
  "boxNumber": "4412",
  "boxDate": "2026-03-01",
  "parentInp": "UIN_PARENT",
  "lastError": null,
  "failedStage": null,
  "diamondFoundCount": 2,
  "diamondSkippedStateCount": 0,
  "holdWriteBack": false,
  "packets": [
    {
      "packetGuid": "P1",
      "weightCt": 0.50,
      "usedWeightCt": 1.20,
      "inp": "UIN_P1",
      "classCode": "9101",
      "subType": "TREATED_GEMSTONES"
    },
    {
      "packetGuid": "P2",
      "weightCt": 0.30,
      "usedWeightCt": 0.80,
      "lastError": "failure text",
      "subType": "TREATED_GEMSTONES"
    }
  ]
}
```

Пока ведомости нет, `parentInp` нет — цель `Waiting`. `lastError` на снимке — текст бизнес-ошибки для Outbound и текст сбоя тика для экрана задач. `failedStage` — имя этапа, на котором упал тик; статус цели при этом остаётся `Executing`, в CADAS этот сбой пока не пишется. `diamondFoundCount` — сколько камней лота прочитано при захвате. `diamondSkippedStateCount` — сколько из них со статусом 100. `holdWriteBack` — отказ «пакеты не найдены»: цель Failed, в CADAS пока не пишем. На пакете `lastError` — `failure[]` Check (overlay `DiamondPacket.DmdkLastError`). Если JSON лота станет огромным — вынести пакеты в `goal_item` (план в database.md).

### `plan_step.PlannedParamsJson` — вход **одного** SOAP

Пишет Planner. Читает адаптер метода. Sender этот JSON не интерпретирует: просит адаптер «дай XML».

Волна Get:

```json
{ "uin": "UIN_PARENT" }
```

Другие ключи того же метода, ровно один на запрос. `page` и `size` необязательны для любого ключа, в том числе для `uin`:

```json
{ "setId": "INP_ВЕДОМОСТИ", "page": 1, "size": 100 }
{ "protocolCertGemId": "НОМЕР_ПРОТОКОЛА", "page": 1, "size": 100 }
{ "specificationId": "НОМЕР_СПЕЦИФИКАЦИИ", "page": 1, "size": 100 }
```

В XML это `UIN_INP`, `setID`, `protocolCertGemID`, `specificationID`.

`SendGetBatchHierarchy` читает иерархию одной партии, не комплектации. `relation` — `child` или `parent`. `page` и `size` необязательны:

```json
{ "uin": "INP_ПАРТИИ", "relation": "child", "page": 1, "size": 100 }
```

В XML: `UIN_INP`, затем `<type><child>1</child></type>` или `<type><parent>1</parent></type>`, затем `page` и `size`, если они заданы. Пустой тег направления не отправляется: в описании метода это признак `true`, в примере apidoc стоит `1`.

Поиск дубликатов (`GoalType = DuplicateSearch`) сам ставит эти запросы. Ключ `setId`: сначала `SendGetBatch` с `setID`, страницами по 500, пока не прочитан `pages`. Из каждого `result` берётся прямой `UIN_INP` вложенной партии. По каждому такому ИНП — `SendGetBatchHierarchy` с `child`, размер 500 и все страницы. Ключ `uin` — сразу иерархия этой партии, без ведомости. Дубликат — один и тот же `description` больше одного раза среди детей. Строки таблицы и файла идут по числовому номеру пакета, при одном номере — по ИНП ГИИС. Для этих номеров WorkerHost читает ИНП пакета в CADAS: `DiamondPacket.Number` — int и уникален. Description, который не целое число, считается пакетом, которого в CADAS нет. Совпавший ИНП — бледно-салатовая строка, другой ИНП в CADAS — бледно-красная, пакет есть и ИНП в CADAS пустой — бледно-жёлтая. Пакета нет — строка без цвета CADAS. Колонка «ИНП CADAS» есть в таблице и в файле `{setId}_set.xlsx` или `{uin}.xlsx`. Поле номеров на готовой карточке ищет эти `description` среди детей иерархии, уже лежащих в `ObservedResultJson`. Пустое поле оставляет таблицу дубликатов. Введённые номера, через запятую, заменяют её таблицей совпадений в порядке ввода; номер, который есть больше одного раза, в этой таблице подсвечен. Файл совпадений `{setId}_set_packets.xlsx` или `{uin}_packets.xlsx`. В ГИИС ничего не регистрируется, в CADAS поиск дубликатов не пишет.

Волна SendBatch (только то, что в этой пачке, не весь лот):

```json
{
  "parentInp": "UIN_PARENT",
  "items": [
    {
      "index": "P1",
      "type": "GEMSTONE",
      "subType": "TREATED_GEMSTONES",
      "phase": "GEMS_TREATMENT",
      "description": "номер пакета",
      "classCode": "917810025300301",
      "okpd2": "32.12.11.121",
      "tnved": "7102.39.000.0",
      "gemType": "DIAMOND",
      "cost": 8.0,
      "weightCt": 0.50,
      "usedWeightCt": 1.20
    }
  ]
}
```

Множитель массы 20000 и стоимости 10000 в этот JSON **не кладём**: адаптер применяет их сам. `cost` — сумма из `dmdk.Diamonds.Cost` до умножения. `classCode` — готовый `PositionCode`, без приставки `91`. OKPD2, TNVED, владелец, тип камня и валюта приходят из секции `LotLoad` настроек.

`SendBatchEdit` и `SendBatchReclassification` пока без планировщика. Planner будущей цели кладёт `items[]` в `PlannedParamsJson`, адаптер пишет только внутренние `<batch>`. Конверт SOAP, подпись, OGRN и IDTOP собирает транспорт, как у `SendBatch`. `index` обязателен: Check сопоставляет `success[]` и `failure[]` по нему. Пачка режется по `giis_method.MaxObjects` = **100**.

Оба метода принимают только партии драгоценных камней: `type` = `GEMSTONE`, `subType` = `TREATED_GEMSTONES` или `SUPPLY_ONLY_GEMSTONES`, вид камня в `batchGemstone` — одно из `DIAMOND`, `DIAMOND_GOST70856_2023`, `DIAMOND_REFINED`, `DIAMOND_RAW`, `DIAMOND_RAW_ARKHANGELSK`, `DIAMOND_POWDERS`, `DIAMOND_PARTIALLY_PROCESSED`. Поля металлов и изделий (`metal`, `metals`, `stones`, `category`, `brand`, `article`) адаптер отвергает.

Корректировка не меняет ИНП. В XML всегда текущий `UIN_INP`, остальные теги — только если поле есть в JSON. `weight` — уже целое ГИИС, как в примере apidoc. `weightCt` — караты, адаптер умножает на 20000. `costs[].amount` и `amountVat` — уже целые XML, без повторного ×10000. Сертификат корректировки — `<certBatch>`.

```json
{
  "items": [
    {
      "index": "1",
      "uin": "6432300000021268",
      "name": "Бриллиант",
      "description": "редактирование реквизитов партии",
      "okpd2": "32.12.11.120",
      "tnved": "7102.39.000.0",
      "weight": 100000,
      "costs": [
        { "type": "P_CONTRACT", "currency": "RUB", "amount": 10000000, "rateVat": "NDS_0", "amountVat": 0 }
      ]
    }
  ]
}
```

Реклассификация создаёт новую партию, текущий ИНП уходит в `parentList`. После успеха родительская партия переходит в терминальную стадию. Тип партии, вид партии и тип камня адаптер не подставляет сам: их передаёт planner, apidoc запрещает их менять. Check возвращает **новый** `UIN_INP`. Сертификат реклассификации — `<cert>`.

```json
{
  "items": [
    {
      "index": "1",
      "name": "партия алмазов",
      "type": "GEMSTONE",
      "subType": "SUPPLY_ONLY_GEMSTONES",
      "phase": "SORTING_GEMS",
      "process": "STORED",
      "okpd2": "08.99.21.110",
      "tnved": "7102.10.000.0",
      "quantity": 2000,
      "weight": 2000,
      "uom": "CTM",
      "gemType": "DIAMOND_RAW",
      "classCode": "110032013014010000",
      "parentUin": "6432100000012875"
    }
  ]
}
```

### `plan_step.ObservedResultJson` — разобранный Check для Planner

Пишет Observe после терминального Check. Сырой XML остаётся в `giis_request.CheckResponseXml`. Planner XML не читает.

GetBatch одной партии:

```json
{ "weightCt": 12.34, "weightRaw": 246800 }
```

Список партий `CheckGetBatch` и дети `CheckGetBatchHierarchy`. В каждый элемент `batches` попадают все прямые поля `result`. Вложенный блок остаётся объектом: `batchGemstone.weightRaw` — вес ведомости, прямой `weight` — вес готового камня. `pages` — сколько страниц ещё запросить. Старый разбор с полем `uin` вместо `UIN_INP` тоже читается.

```json
{
  "page": 1,
  "pages": 2,
  "batches": [
    {
      "UIN_INP": "INP",
      "name": "наименование",
      "description": "номер пакета",
      "weight": 40000,
      "batchGemstone": { "type": "DIAMOND", "weightRaw": 999999 }
    }
  ]
}
```

Снимок поиска дубликатов в `TargetParamsJson` цели `DuplicateSearch`: `key` (`uin` или `setId`), `value`, `ready`, `dismissed`, `cadasNote`, `rows` (`description`, `uin`, `name`, `weightCt`, `cadasFound`, `cadasInp`, `cadasMatch`). `cadasMatch`: `match`, `other`, `empty` или `none`. `dismissed` — оператор убрал карточку с экрана, цель в базе остаётся. Пока задача выполняется, «Убрать» недоступно. Файл Excel предлагается только если в `rows` есть строки.

SendBatch:

```json
{
  "success": [{ "index": "P1", "inp": "UIN_P1" }],
  "failure": [{ "index": "P2", "code": "…", "message": "…" }]
}
```

Успешные index в XML больше не попадают. Перед повтором `failure[]` LotLoad читает детей ведомости (`SendGetBatchHierarchy`, `child`, все страницы). Один номер пакета — ИНП из `UIN_INP`, SendBatch не повторяется. Номера нет — новая волна только этого index. Номер у нескольких ИНП — пакет повторно не регистрируется.

### `giis_request.ErrorInfoJson` — транспорт, не бизнес

SOAP fault, таймаут, `ValidateXML`, «messageId есть, Check не нашёл». Для Health и разбора. Код ошибки дублируется в `ErrorCode`. Planner по этому полю гейты не считает — он смотрит `ObservedResultJson` и статус шага.

```json
{ "fault": "ValidateXML", "detail": "…" }
```

### `giis_method.ConstraintsJson` — хвост каталога метода

То, что ещё не вынесли в колонки: `unit=CTM`, `supports_parentList`, пометка empirical. **MaxObjects уже колонка**, не JSON.

`weight_unit_multiplier: 20000` сейчас здесь. Имеет смысл сделать колонку `WeightUnitMultiplier` (как MaxObjects), JSON оставить для редких quirks. Пока колонки нет — адаптер читает JSON.

### `batch_version.CharacteristicsJson`

Не для LotLoad-оркестрации. Запас под OKPD2 / признаки версии ИНП, если понадобятся.

---

## Настройки: не всё в appsettings

Три полки. Смешивать вредно: «поменять 20000 на тесте» сломает протокол ГИИС, и тест перестанет быть тестом.

### 1. Окружение — `appsettings` / User Secrets

Уже есть: строки БД, URL ProxyService, секрет, **интервалы опроса воркеров** (`Workers:*PollSeconds`).

Туда же:

- почта алмазов, период напоминания (`Notifications:ParentMissing`)
- политика Check как **операционные** числа с дефолтами как в `GiisCheckPolicy`:

```json
"Giis": {
  "Check": {
    "FirstDelaySeconds": 5,
    "MaxDelaySeconds": 300,
    "MaxAttempts": 100,
    "TimeToLiveHours": 24,
    "JitterMinFraction": 0.05,
    "JitterMaxFraction": 0.10
  }
}
```

На тесте можно ужать TTL; в коде — валидация (MaxAttempts ≥ 1, задержки > 0). Лестница 5/10/20/40 остаётся в коде: это формула, не пять независимых «магических» ключей без смысла.

### 2. Каталог методов — таблица `giis_method`

Разные методы — разные лимиты. Не кладём одно `MaxObjects` в appsettings: у Check лимита объектов нет, у SendBatch/SendGetBatch сейчас 50.

| Что | Где | Меняем когда |
|---|---|---|
| MaxObjects SendBatch = **50** | колонка | как `SendBatchPackSize` алмазов. LoadLot сейчас `PositionsBatchSize = 30` |
| MaxXmlSize = 524000 | колонка | лимит прокси |
| SendGetBatch MaxObjects = **50** | колонка | тот же лимит пачки, что у SendBatch |
| SendBatchEdit и SendBatchReclassification MaxObjects = **100** | колонка | потолок apidoc, не выбранные 50 у SendBatch |

Править можно SQL без релиза, это осознанно: лимит пачки — свойство ГИИС, не стенда.

### 3. Протокол ГИИС — не настройки стенда

**20000 и `CTM`** — единица измерения в XML (`weight` в условных единицах). Это не «конфиг контура». В appsettings их **не** выносим: иначе тестовый контур начнёт слать другие цифры, чем прод.

Место: константа адаптера и/или колонка `giis_method.WeightUnitMultiplier`. Сейчас дубль в `ConstraintsJson` — уберём, когда появится колонка.

Итого: интервалы воркеров и Check — да, в настройки. Размер пачки SendBatch (50) — в справочник метода. 20000 — протокол, не `appsettings`.
