# MVP Scope — Flux LotLoad

## Цель

Заменить консольную утилиту **LoadLot**. CADAS остаётся поставщиком задачи и производственных данных. Flux исполняет цикл ГИИС и возвращает результат.

Платформа шире MVP. В этом файле — только то, без чего нельзя выключить LoadLot.

## В scope

| Область | Описание |
|---------|----------|
| Вход | Poll CADAS: Task type DiamondLot, state **1010**, не в ошибке |
| Снимок | Состав лота, used-weight, родительский ИНП ведомости |
| Гейты | Predecessor: ведомость загружена. Нет — `Waiting`, письмо алмазам (`BoxNumber`/`BoxDate`), автопродолжить при `DmdkCode`. Observed: `SendGetBatch`/`CheckGetBatch` — хватает массы |
| GIIS | Пары `SendGetBatch`/`CheckGetBatch`, `SendBatch`/`CheckBatch`. Check: 5/10/20/40/300 с + jitter, макс. 100 попыток или 24 ч |
| XML | `GEMSTONE` / `TREATED_GEMSTONES` / `GEMS_TREATMENT`, `parentList`, `index` = GUID пакета |
| Выход | `DiamondLot` + `DiamondPacket` в overlay CADAS, `DmdkCode` на пакетах, Task **Finished** или **Error** |
| Flux DB | goal, step, giis_request, giis_request_archive, batch_version, inbound_registry |
| Workers | Inbound, ParentWatch, GoalProgress, Sender, Check, Archive, Outbound, Health |
| Качество | Restart-safe, идемпотентный Send, PartialSuccess по всем success/failure |

## Out of scope

- Зеркалирование 1020/1030/1040 в CADAS
- Blazor / операторский UI
- CADAS → Flux API (вместо poll)
- Другие Planner (заказчик выберет после cutover LoadLot)
- Смена схемы CADAS

## Граница CADAS ↔ Flux

```text
CADAS Task 1010  ──poll──►  Flux: BusinessGoal LotLoad
                            снимок + план + Send/Check только в FluxDb
CADAS overlay    ◄──write──  DiamondLot / DiamondPacket.DmdkCode / Finished|Error
```

Пока родительская ведомость не загружена, цель в Flux = **Waiting** (не Error): письмо представителю алмазов с `{BoxNumber}` и `{BoxDate}`, дальше Flux сам ждёт появления `DmdkCode` и продолжает. Оператору бриллиантов не нужно повторно запускать утилиту.

## Критерии готовности MVP

- [ ] Лот из N пакетов уходит в ГИИС без консоли LoadLot
- [ ] Predecessor и Observed гейты работают раздельно
- [ ] Нет родителя: письмо с BoxNumber/BoxDate, цель Waiting, после загрузки ведомости лот уходит сам
- [ ] PartialSuccess: перед повтором проверка номера среди детей ведомости; повтор только если номера нет, успешные ИНП уже в CADAS
- [ ] Перезапуск WorkerHost не дублирует Send
- [ ] Audit XML send/check в `giis_request`
- [ ] Параллельный прогон vs LoadLot на тестовом контуре совпадает по ИНП пакетов

## Фазы

См. [roadmap.md](roadmap.md).
