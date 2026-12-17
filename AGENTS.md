# Правила разработки Flux

Обязательны для агента и для человека. Конфликт с запросом — сначала вопрос заказчику, затем правка `docs/architecture.md`.

## Документы

- Архитектура: `docs/architecture.md` — контракт. Не расходиться молча.
- MVP: `docs/mvp-scope.md`
- Фазы и приёмка: `docs/roadmap.md`
- Схема FluxDb: `docs/database.md` — поля, связи, индексы; обновлять вместе с миграцией
- Проход LotLoad: `docs/lotload-walkthrough.md`
- JSON, IdempotencyKey, настройки: `docs/payloads.md`
- Легаси LotLoad: `~/work/LoadLot.md` (эталон XML и гейтов, не эталон оркестрации)

Смена поведения цели, гейта, write-back или транспорта — обновить соответствующие docs в том же изменении.

## Границы

- Схему **CADAS не менять** без явной просьбы.
- SQL к CADAS — только в `Flux.Infrastructure.Cadas`.
- SOAP и XML ГИИС — только в `Flux.Infrastructure.Giis`.
- Planner не вызывает SOAP и не читает XML.
- Worker не принимает бизнес-решений (масса, гейты, какой метод).
- Секреты и URL прокси не коммитить.

## Платформа

- Новая бизнес-операция = новый `IGoalPlanner` (+ адаптер метода/поставщика при необходимости).
- Ядро (`BusinessGoal`, `PlanStep`, `GiisRequest`, workers) не заточено под одну цель; **сейчас в работе LotLoad и чтение «Поиск дубликатов»**. Другой Planner не начинать без явной команды заказчика.
- Имена таблиц CADAS не протекают в `Flux.Domain`.
- JSON в FluxDb писать через `FluxJson`. Кириллица остаётся буквами. `JsonSerializer.Serialize` без `JavaScriptEncoder.UnsafeRelaxedJsonEscaping` не вызывать.

## ГИИС

- Транспорт: SOAP `HttpClient`, не новая WCF-обёртка.
- Всегда пара `Send…` / `Check…`. Метода `GetBatch` нет.
- Check — единственная истина результата. Backoff только для Check: `GiisCheckPolicy` (5/10/20/40/300 с + jitter 5–10%). Лимит 100 Check или 24 ч → Failed.
- Интервал 120 с не использовать.
- PartialSuccess: обработать все `success[]` и все `failure[]`.
- Масса: карат × 20000, `CTM`.
- SendBatch / SendGetBatch режутся по `giis_method.MaxObjects` (**50**). LoadLot на контуре сейчас SendBatch по 30 — число SOAP-пачек может отличаться.
- Не дублировать Send, если `messageId` уже есть. Счётчик попыток к Send не относится. Ошибка Send без `messageId` не возвращает запрос в `New`.

## LotLoad

- Нет родительского `DmdkCode` → `Waiting` + уведомление алмазам (`BoxNumber`, `BoxDate`), затем автопродолжить. Не Error, не `IsInError`, не «перезапусти LoadLot».
- Used-weight корректировать в снимке Flux, не в мастере `CadasDiamonds`, пока заказчик не сказал иначе.
- Overlay `DiamondLot` / `DiamondPacket` писать: остальной CADAS их ждёт.

## Тесты

- Юнит: парсер Check (все success/failure, Message not found), GiisCheckPolicy, адаптеры XML.
- Интеграция: Health / `SendGetBatch`+`CheckGetBatch` на debug-прокси — когда контур доступен (`FLUX_GIIS_URL`).
- Не копировать баги LoadLot (FinishStep логирует ERROR на успехе; разбор Check обрывается на первой failure).
