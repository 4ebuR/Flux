# MVP Scope — Flux LotLoad

## Цель

Заменить консольную утилиту загрузки лота в GIIS. CADAS остаётся источником производственных данных; Flux — оркестратор интеграции.

## В scope

| Область | Описание |
|---------|----------|
| Вход | Poll CADAS: Task type DiamondLot, state **1010** |
| Выход | `DiamondPacket.DmdkCode` + Task **Finished** или **Error** |
| GIIS | `SendGetBatch` (pre-flight массы), `SendBatch` + `CheckBatch` |
| Модель | `SendBatch` + `parentList` (как LoadLot), index = GUID пакета |
| Flux DB | `business_goal`, `plan_step`, `gis_request`, `batch_version`, `inbound_registry` |
| Workers | InboundGoal, Sender, Check, GoalProgress, OutboundSync, Health |
| Качество | Restart-safe, idempotency, PartialSuccess (retry только failure[]) |

## Out of scope (после MVP)

- Blazor UI
- Сценарий «Ввоз ДК» (ApplicationControl → Deal → Batch)
- Union, Divide, Reclassification
- CADAS → Flux API (целевая архитектура; MVP = poll + write-back)
- Зеркалирование статусов 1020/1030/1040 в CADAS

## Граница CADAS ↔ Flux

```text
CADAS (1010)  ──poll──►  Flux: BusinessGoal LotLoad
                         … оркестрация только в Flux DB …
CADAS         ◄──write──  Flux: INP + Finished/Error
```

## Критерии готовности MVP

- [ ] Лот из N пакетов загружается без консольной утилиты
- [ ] Pre-flight проверка массы родителя до SendBatch
- [ ] PartialSuccess: повтор только для failed index
- [ ] Перезапуск WorkerHost не дублирует Send
- [ ] Audit: XML send/check в `gis_request`

## Фазы реализации

1. Скелет + миграции Flux DB
2. Transport Send/Check + интеграционный тест GIIS
3. CADAS inbound/outbound adapters
4. LotLoadPlanner + GoalRunner
5. Параллельный прогон vs legacy + cutover
