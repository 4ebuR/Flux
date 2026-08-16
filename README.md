# Flux

Оркестратор интеграции с **ГИИС ДМДК** через ProxyService.

Flux преобразует бизнес-задачи учётной системы (CADAS) в последовательность операций GIIS (Send/Check), хранит состояние в собственной БД и восстанавливается после перезапуска.

## MVP

Первый сценарий: **загрузка лота** (LotLoad) — замена консольной утилиты LoadLot.

- **Вход:** CADAS Task state `1010` (лот готов к выгрузке в GIIS)
- **Выход:** ИНП по пакетам в CADAS + Task Finished/Error
- **Стек:** .NET 8, MSSQL, Clean Architecture

Подробнее: [docs/mvp-scope.md](docs/mvp-scope.md)

## Структура solution

```text
src/
  Flux.Domain                          — доменная модель
  Flux.Application                     — сценарии, Planner, порты
  Flux.Infrastructure.Persistence    — EF Core, MSSQL
  Flux.Infrastructure.Giis           — WCF/SOAP, адаптеры GIIS
  Flux.Infrastructure.Cadas          — inbound/outbound CADAS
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
```

## Конфигурация

Скопируйте `src/Flux.WorkerHost/appsettings.Development.json` и задайте:

- `ConnectionStrings:FluxDb` — база Flux (отдельно от CADAS)
- `ConnectionStrings:CadasDb` — read/write CADAS (тестовый контур)
- `Giis:ProxyServiceUrl`, `Giis:SecretKey`

Секреты не коммитить. Локальные overrides: `appsettings.Development.local.json` (в `.gitignore`).

## GitHub

Приватный репозиторий. После создания repo на GitHub:

```bash
git remote add origin git@github.com:<org>/flux.git
git push -u origin main
```

## Документация

- Архитектура: `FluxArch.md` (в Downloads / docs по мере переноса)
- MVP scope: [docs/mvp-scope.md](docs/mvp-scope.md)
