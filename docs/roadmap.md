# Flux — дорожная карта MVP

Подробный план по фазам см. в обсуждении архитектуры. Краткий чеклист:

## Фаза 0 — Подготовка
- [x] Репозиторий `~/Flux`, .NET 8 solution
- [ ] GitHub private remote
- [x] `docs/mvp-scope.md`
- [ ] Seed `giis_method` (после Persistence)

## Фаза 1 — Скелет + БД
- [x] Проекты по Clean Architecture
- [ ] EF Core миграции (FluxDb)
- [ ] Порты Application

## Фаза 2 — Transport
- [ ] WCF client ProxyService
- [ ] SendBatch / SendGetBatch adapters
- [ ] SenderWorker, CheckWorker

## Фаза 3 — CADAS
- [ ] ICadasLotSource, ICadasResultSink
- [ ] InboundGoalWorker, OutboundSyncWorker

## Фаза 4 — LotLoadPlanner
- [ ] Pre-flight mass, chunking, PartialSuccess
- [ ] GoalRunner, GoalProgressWorker

## Фаза 5 — Cutover
- [ ] Параллельный прогон vs legacy
- [ ] Runbook
