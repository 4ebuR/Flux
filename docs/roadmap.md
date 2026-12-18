# Flux — roadmap

Контракт фаз до **выключения LoadLot**. Каждая фаза заканчивается **демо заказчику**. Без закрытия фазы следующая не начинается.

Другие Planner в эту дорожную карту **не входят**. Что будет следующим после cutover — решает заказчик.

```text
0 Подготовка     1 Скелет+БД     2 Транспорт     3 Поставщик
     ✓                ✓               ●               ●
                                              4 LotLoad     5 Cutover
                                                ○             ○
```

---

## Фаза 0 — Подготовка

**Статус:** закрыта

- [x] Репозиторий `~/Flux`, .NET 8
- [x] GitHub remote
- [x] Черновик scope
- [x] Seed `giis_method`

---

## Фаза 1 — Скелет + FluxDb

**Статус:** закрыта (с оговоркой)

- [x] Проекты Clean Architecture
- [x] Миграция `InitialCreate`
- [x] Порты и репозитории

**До фазы 4:** ключ `inbound_registry` = `(SourceSystem, GoalType, ExternalId)`. Check — `GiisCheckPolicy` (не 120 с).

---

## Фаза 2 — Транспорт ГИИС

**Статус:** код готов; живая приёмка — на закрытом контуре (прокси и UIN сюда не выносятся)

**Зачем:** без рабочего Send/Check нет платформы.

**Сделать**

- SOAP-клиент ProxyService (`HttpClient`, не WCF)
- Health
- Пары `SendGetBatch`/`CheckGetBatch`, `SendBatch`/`CheckBatch` (отдельного GetBatch нет)
- Разбор `PREPARED`, `success[]`, `failure[]`, `Message not found`
- SenderWorker, CheckWorker, HealthWorker, ArchiveWorker
- Check: backoff 5/10/20/40/300 с + jitter 5–10%; лимит 100 Check или 24 ч → Failed; `PREPARED` закрывает `messageId`; Send без `messageId` не больше 10 раз, при `messageId` не повторять
- Audit XML в `giis_request`

**Приёмка**

- Health на debug-прокси проходит
- Фикстуры Check (успех, failure, pending, PREPARED) разбираются юнит-тестами
- Юнит-тесты `GiisCheckPolicy` (нет интервала 120 с)
- Интеграционный `SendGetBatch`/`CheckGetBatch` по известному UIN тестового контура (если контур доступен)

**Демо:** лог Health + один round-trip SendGetBatch/CheckGetBatch.

```bash
dotnet run --project src/Flux.WorkerHost -- --probe health
FLUX_GIIS_TEST_UIN=<UIN> dotnet run --project src/Flux.WorkerHost -- --probe get-batch
```

URL и секрет: `Giis:*` в appsettings / User Secrets, либо `FLUX_GIIS_URL` / `FLUX_GIIS_SECRET`. Probe не поднимает воркеры и не требует FluxDb.

---

## Фаза 3 — Поставщик CADAS

**Статус:** код готов; живая приёмка — на закрытом контуре

**Зачем:** порты `ITaskSource` / `IResultSink` на реальном CADAS для LotLoad.

**Сделать**

- Чтение Task: тип DiamondLot, state 1010, не error
- Снимок на захват
- Запись overlay: `DiamondLot`, `DiamondPacket`, Task Finished/Error
- InboundWorker, OutboundWorker
- Схему CADAS не менять

**Приёмка**

- На тестовой БД захват одного 1010 создаёт `business_goal` и снимок
- Повторный poll того же TaskGuid не создаёт вторую цель
- Write-back тестовых ИНП появляется на `DiamondPacket`
- Нет родителя → цель `Waiting`, Error не ставится; повторный poll не создаёт вторую цель
- Письмо на тестовый адрес с `{BoxNumber}` и `{BoxDate}` уходит **один раз** на бокс

**Демо:** таблица «было в CADAS / стало в FluxDb / write-back» по одному лоту, без реальной отправки в ГИИС.

---

## Фаза 4 — LotLoadPlanner

**Статус:** в работе

**Зачем:** бизнес-алгоритм LoadLot внутри платформы.

**Сделать**

- Predecessor + Observed гейты
- Расчёт used-weight (корректировка только в снимке)
- Нарезка пачек по `giis_method.MaxObjects`
- GoalRunner / GoalProgressWorker
- PartialSuccess → проверка номера среди детей ведомости, затем волна только для пакета, которого нет
- XML TREATED_GEMSTONES + `parentList` как в LoadLot

**Приёмка**

- Юнит-тесты: нет родителя; массы не хватает; хватает после scale; дубль бокса; часть failure
- Рестарт посреди Check: Send не повторяется
- На debug-ГИИС тестовый лот получает ИНП

**Демо:** один тестовый лот end-to-end vs эталонный XML/поведение LoadLot.

---

## Фаза 5 — Cutover

**Зачем:** выключить консоль LoadLot.

**Сделать**

- Параллельный прогон (Flux на test, сверка с LoadLot)
- Runbook: включение, откат, что делать если родитель не загружен
- Пачка SendBatch = 50 (`giis_method.MaxObjects`). LoadLot на том же контуре сейчас режет по 30 — число сообщений ГИИС может не совпасть, ИНП пакетов должны.

**Приёмка**

- На выборке лотов ИНП пакетов совпадают с легаси (или расхождения объяснены и приняты)
- Откат: консоль включается, Flux останавливается, полузаконченные цели не двоят Send
- Подпись заказчика на выключение LoadLot на контуре

**Демо:** сверка N лотов + решение go/no-go.

---

## Как заказчик чекает разработку

1. Фаза не закрыта без демо из колонки «Демо».
2. Схему CADAS не трогаем, пока заказчик не написал «меняем».
3. Мутация ГИИС на prod — только после подписи фазы 5.
4. Расхождение с [architecture.md](architecture.md) — сначала правка документа, потом код.
5. Журнал решений: `docs/architecture.md` §13 и git-история.
6. Следующий Planner после фазы 5 в roadmap не закладываем.
