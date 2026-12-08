# Flux

Платформа оркестрации интеграции с **ГИИС ДМДК** через ProxyService.

Поставщик бизнес-задач (сегодня CADAS) отдаёт намерение. Flux строит план, исполняет Send/Check, хранит состояние в собственной БД и возвращает результат. Рестарт не теряет работу и не дублирует Send.

## MVP

Первая цель: **LotLoad** — замена консоли LoadLot.

- **Вход:** CADAS Task DiamondLot, state `1010`
- **Выход:** overlay `DiamondPacket.DmdkCode` + Task Finished/Error
- **Стек:** .NET 8, MSSQL, модульный монолит

Контракт: [docs/architecture.md](docs/architecture.md) · scope: [docs/mvp-scope.md](docs/mvp-scope.md) · фазы: [docs/roadmap.md](docs/roadmap.md)

## Структура solution

```text
src/
  Flux.Domain                          — доменная модель
  Flux.Application                     — сценарии, Planner, порты
  Flux.Infrastructure.Persistence    — EF Core, MSSQL
  Flux.Infrastructure.Giis           — SOAP HttpClient, адаптеры методов GIIS
  Flux.Infrastructure.Cadas          — поставщик задач CADAS (inbound/outbound)
  Flux.WorkerHost                    — фоновые workers
tests/
  Flux.UnitTests
  Flux.IntegrationTests
```

## Быстрый старт

```bash
# восстановление пакетов
dotnet restore

# сборка
dotnet build

# запуск worker (после настройки appsettings)
dotnet run --project src/Flux.WorkerHost

# приёмка фазы 2: Health / GetBatch на debug-прокси, без FluxDb
dotnet run --project src/Flux.WorkerHost -- --probe health
dotnet run --project src/Flux.WorkerHost -- --probe get-batch --uin <UIN>
```

## Конфигурация

Скопируйте `src/Flux.WorkerHost/appsettings.Development.json` и задайте:

- `ConnectionStrings:FluxDb` — база Flux (отдельно от CADAS)
- `ConnectionStrings:CadasDb` — read/write CADAS (тестовый контур)
- `Giis:ProxyServiceUrl`, `Giis:SecretKey`

Интеграционные тесты на debug-прокси: `FLUX_GIIS_URL`, `FLUX_GIIS_SECRET`, опционально `FLUX_GIIS_TEST_UIN`.

Секреты не коммитить. Локальные overrides: `appsettings.Development.local.json` (в `.gitignore`).

## GitHub

Приватный репозиторий. После создания repo на GitHub:

```bash
git remote add origin git@github.com:<org>/flux.git
git push -u origin main
```

## Документация

- Архитектура (контракт): [docs/architecture.md](docs/architecture.md)
- MVP scope: [docs/mvp-scope.md](docs/mvp-scope.md)
- Roadmap и приёмка фаз: [docs/roadmap.md](docs/roadmap.md)
- База данных: [docs/database.md](docs/database.md)
- Проход LotLoad по полям: [docs/lotload-walkthrough.md](docs/lotload-walkthrough.md)
- JSON, IdempotencyKey, настройки: [docs/payloads.md](docs/payloads.md)
- Правила разработки: [AGENTS.md](AGENTS.md)
