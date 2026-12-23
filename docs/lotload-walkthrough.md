# LotLoad — проход по данным

Пример, чтобы было видно, **кто пишет в какие поля** от `1010` до закрытия задачи в CADAS. Это контракт планировщика, не код CheckWorker.

Условный лот: TaskGuid `T1`, LotGuid `L1`, два камня → два пакета `P1`, `P2`. Родительская ведомость: BoxNumber `4412`, дата `2026-03-01`. ИНП ведомости сначала нет, потом `UIN_PARENT`.

```text
CADAS 1010  →  Inbound  →  FluxDb (цель/шаги/запросы)
                         →  Sender/Check (ГИИС)
                         →  Outbound  →  CADAS overlay + Finished
```

Workers **не** ходят в CADAS, кроме Inbound (чтение + захват 1015) и Outbound (ИНП и финал). GoalProgress читает CADAS только на гейте родителя (`Boxes4BA`).

---

## 0. CADAS до Flux

Читаем, не пишем:

- `Tasks`: Type = DiamondLot, State = **1010**, IsInError = 0, TaskGUID = `T1`, MainItemGUID = `L1`
- `CadasDiamondLot` / `CadasDiamonds` — состав и массы
- номер/дата ведомости → `Boxes4BA` / `RoughBox.DmdkCode`

---

## 1. Захват (Inbound, один цикл)

CADAS: список TaskGUID с типом DiamondLot, **1010**, не error. Нет в `inbound_registry` → берём только эту.

| Куда | Что пишем |
|---|---|
| `inbound_registry` | SourceSystem=`CADAS`, ExternalId=`T1`, BusinessGoalId=`G1`, ClaimedAt=now |
| `business_goal` | Id=`G1`, GoalType=`LotLoad`, Status=**Planning**, SourceDocument=`L1` (или `T1`), TargetParamsJson=снимок (пакеты ещё без ИНП родителя, BoxNumber/BoxDate есть, diamondFoundCount и diamondSkippedStateCount), CreatedAt, UpdatedAt |
| CADAS `Tasks` | State **1010 → 1015** (взято во Flux; из корзины 1010 пропадает) |

Повторный poll: `T1` уже в реестре → **ничего**. Состав лота повторно не читаем.

Камни `DiamondState = 100` в снимок не входят, их число остаётся в `diamondSkippedStateCount`. Если после отбора пакетов нет, Planner ставит **Failed**: «Пакеты не найдены.» или «Пакеты не найдены: все камни в статусе 100.» Цель в CADAS этим отказом пока не закрывается.

Если родителя нет: Status цели сразу **Waiting**, письмо алмазам (BoxNumber/BoxDate) один раз на бокс. CADAS остаётся 1015, не Error.

---

## 2. Ожидание ведомости (GoalProgress)

Пока `Waiting`: раз в тик читаем `Boxes4BA`. FluxDb кроме UpdatedAt цели не трогаем. Письмо повторно не шлём (ключ бокса уже уведомлён).

Появился `DmdkCode = UIN_PARENT`:

| Куда | Что |
|---|---|
| `business_goal.TargetParamsJson` | Дописываем ParentInp=`UIN_PARENT` |
| `business_goal.Status` | Waiting → **Planning** |
| `batch` + `batch_version` | Партия родителя: Inp=`UIN_PARENT`, ProducedByStepId=**NULL** (внешняя версия), IsCurrent=1 |

Overlay `DiamondLot` в CADAS: строка лота с родительским ИНП (как LoadLot на 1020). Пакеты — на следующем шаге.

---

## 3. Observed: масса родителя в ГИИС

Planner создаёт **волну 0**, один шаг Get.

| Куда | Что |
|---|---|
| `plan_step` `S0` | BusinessGoalId=`G1`, WaveNumber=0, MethodName=`SendGetBatch`, Status=**Planned**, PlannedParamsJson=`{ "uin": "UIN_PARENT" }` |
| `giis_request` `R0` | PlanStepId=`S0`, Status=**New**, MethodName=`SendGetBatch`, IdempotencyKey=`LotLoad\|T1\|SendGetBatch\|uin:UIN_PARENT`, CheckAttemptCount=0, IsMutating=0 |
| `plan_step.Status` | **Dispatched**, GiisRequestId=`R0` |
| `business_goal.Status` | **Executing** |

Sender: SOAP SendGetBatch → `R0.MessageId`, SendRequestXml/SendResponseXml, Status=**SentToProxy**, NextCheckAt=now+5с (±jitter), CheckDelaySeconds=5.

CheckWorker (только Check): пока не PREPARED — CheckAttemptCount++, NextCheckAt по лестнице 5/10/20/40/300. XML Check в CheckResponseXml. GiisStatus=ACCEPTED/PROCESSING/PREPARED.

Терминальный Check:

| Куда | Что |
|---|---|
| `giis_request` | Status=**Success**, CheckResponseXml=итог |
| `plan_step` | Status=**Completed**, ObservedResultJson=`{ "weightCt": 12.34 }` (weight/20000) |
| снимок | used-weight пакетов, если массы мало — scale **только в JSON снимка**, не в мастере `CadasDiamonds` |

Массы не хватает даже после scale → цель **Failed**, Outbound: CADAS Error. ГИИС мутаций не было.

---

## 4. Overlay пакетов в CADAS (до SendBatch)

Как LoadLot на 1030: пакеты должны существовать до отправки, `index` = GUID пакета.

| Куда | Что |
|---|---|
| CADAS `DiamondPacket` | `P1`, `P2`: Weight, UsedWeight из снимка, PositionCode=`91`+код позиции, DmdkCode=NULL, DmdkSyncState=0 |
| `TargetParamsJson` | PacketGuid=`P1`/`P2` (те же GUID) |

---

## 5. План SendBatch (волна 1)

Два пакета, лимит `giis_method.MaxObjects` = 50 → **один** шаг. Лот из 120 пакетов → три шага SendBatch (50+50+20).

| Куда | Что |
|---|---|
| `plan_step` `S1` | WaveNumber=1, MethodName=`SendBatch`, PlannedParamsJson=два batch (GEMSTONE / TREATED_GEMSTONES, parentList UIN_PARENT, index=`P1`/`P2`), Status=Planned |
| `giis_request` `R1` | Status=New, IsMutating=1, IdempotencyKey=`LotLoad\|T1\|SendBatch\|packets:{sha256(P1,P2)}` |

Sender: SendBatch → MessageId, XML audit, NextCheckAt=+5с, Status=SentToProxy. **Повторного Send не будет**, пока есть MessageId.

---

## 6. CheckBatch и PartialSuccess

PREPARED, например `P1` success (ИНП `UIN_P1`), `P2` failure.

| Куда | Что |
|---|---|
| `giis_request R1` | Status=**PartialSuccess**, CheckResponseXml |
| `plan_step S1` | Status=**PartialSuccess**, ObservedResultJson=success/failure по index |
| `batch` + `batch_version` | Версия пакета P1: Inp=`UIN_P1`, ProducedByStepId=`S1`, IsCurrent=1 |
| `batch_lineage` | Parent=`UIN_PARENT` version → Child=P1 version |
| CADAS `DiamondPacket` P1 | DmdkCode=`UIN_P1`, sync Finished |
| CADAS `DiamondPacket` P2 | ещё без ИНП, LastError из failure |

Если оба success — повтора нет. Если Check исчерпал 100 попыток или 24 ч — `giis_request` **Error**, шаг Failed, цель Failed (успевшие ИНП в CADAS уже лежат). Пакет из `failure[]` к повтору сразу не идёт: сначала шаг 7.

---

## 7. Проверка номера перед повтором

Для каждого пакета без ИНП после SendBatch читаем детей ведомости `UIN_PARENT`. Это `SendGetBatchHierarchy`, направление `child`, все страницы, размер страницы 500. Дубликаты не ищем: смотрим прямой `description` (номер пакета).

| Что нашли | Что делаем |
|---|---|
| Ровно один ребёнок с этим номером | Берём его `UIN_INP` как ИНП пакета. Повторный SendBatch для него не ставим. ИНП пишется в снимок, `batch_version`, lineage и overlay `DiamondPacket`, как после success |
| Номера нет | Повторный SendBatch только для этого пакета |
| Номер у нескольких разных ИНП | ИНП не выбираем и пакет повторно не регистрируем. Цель Failed |

Чтение ставится один раз. Если повторный SendBatch тоже не дал ИНП, цель Failed, без третьей регистрации.

Пока страницы детей не собраны, SendBatch не повторяется. Ошибка чтения детей — цель Failed.

---

## 8. Закрытие (Outbound)

Если пакеты есть и у всех уже ИНП, SendBatch не ставится, цель Completed.

Все пакеты с ИНП:

| Куда | Что |
|---|---|
| `business_goal` | Status=**Completed**, UpdatedAt |
| CADAS `Tasks` | **Finished** (не Error), IsInError=0 |

Часть пакетов так и с failure / TTL:

| Куда | Что |
|---|---|
| `business_goal` | **Failed** |
| CADAS `Tasks` | Error / IsInError (как принято в CADAS), текст |

`inbound_registry` **не удаляем**: `T1` нельзя захватить второй раз, даже если статус в CADAS сбойно вернут на 1010.

---

## 9. Архив (после финала)

Горячая таблица для CheckWorker — `giis_request` (фильтр NextCheckAt). После Completed/Failed строки `R0`, `R1`, `R2` **переезжают** в `giis_request_archive` (+ ArchivedAt), из операционной таблицы удаляются. Цель и шаги либо остаются для разбора, либо уезжают тем же циклом (см. database.md). CheckWorker закрытые заявки больше не видит.

---

## Что не пишем

- CADAS 1020/1030/1040 в MVP не зеркалим (кроме захвата **1015** и финала Finished/Error).
- Мастер `CadasDiamonds.RoughDiamondWeight` не трогаем.
- Sender не пишет CADAS. CheckWorker не пишет CADAS. Planner не вызывает SOAP.

## Карта «этап → таблицы»

| Этап | FluxDb | CADAS |
|---|---|---|
| Захват | inbound_registry, business_goal | Tasks 1015 |
| Нет родителя | goal Waiting | письмо; 1015 |
| Родитель появился | snapshot, batch_version родителя | DiamondLot + DmdkCode родителя |
| SendGetBatch/Check | plan_step S0, giis_request R0 | — |
| Перед SendBatch | snapshot GUID пакетов | DiamondPacket P1,P2 без ИНП |
| SendBatch/Check | S1, R1, version/lineage по success | DmdkCode на успешных пакетах |
| Проверка номера | SendGetBatchHierarchy child, все страницы | ИНП, если номер нашёлся один раз |
| Повтор, если номера нет | S2, R2 только такой пакет | — |
| Финал | goal Completed/Failed | Task Finished/Error |
| После финала | giis_request → archive | — |
