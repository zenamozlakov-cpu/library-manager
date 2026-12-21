# 📚 Система управления библиотекой

**Настольное приложение для учёта книжного фонда, читателей, выдач и бронирований.**

![.NET](https://img.shields.io/badge/.NET-9.0-purple)
![WPF](https://img.shields.io/badge/UI-WPF-blue)
![PostgreSQL](https://img.shields.io/badge/Database-PostgreSQL%2018-4169E1)
![Tests](https://img.shields.io/badge/Tests-22%20passing-brightgreen)

## Содержание

- [Фотоотчёт](#фотоотчёт)
- [О проекте](#о-проекте)
- [Возможности](#возможности)
- [Технологии и требования](#технологии-и-требования)
- [Быстрый запуск](#быстрый-запуск)
- [Подключение PostgreSQL](#подключение-postgresql)
- [Сборка и тесты](#сборка-и-тесты)
- [Сборка для преподавателя](#сборка-для-преподавателя)
- [Структура проекта](#структура-проекта)

## Фотоотчёт

| Скриншот | Описание |
|---|---|
| ![Главное окно библиотеки](docs/screenshots/01-main-window.png) | Главное окно, показатели фонда и поиск демонстрационной книги по ISBN. |
| ![Список должников](docs/screenshots/02-overdue.png) | Вкладка контроля просроченных выдач. |

## О проекте

«Система управления библиотекой» — WPF-приложение на C# и .NET 9. Данные хранятся в PostgreSQL при заданной строке подключения. Для быстрого локального запуска приложение использует SQLite и добавляет демонстрационные записи при первом старте.

## Возможности

- Каталог книг и читателей с добавлением, редактированием, удалением и поиском.
- Учёт выдачи и возврата книг с контролем доступных экземпляров и сроков.
- Список должников и расчёт дней просрочки.
- FIFO-очередь бронирований.
- Популярность книг по количеству выдач и журнал действий.
- Раздельные роли PostgreSQL для миграций и работы приложения.
- Unit-тесты правил, запросов и базовых файлов проекта.

## Технологии и требования

| Компонент | Использование |
|---|---|
| C#, .NET 9, WPF | Приложение для Windows |
| Entity Framework Core 9 | Доступ к данным и миграции |
| PostgreSQL 18, Npgsql | Основная база данных |
| SQLite | Локальный демонстрационный режим |
| xUnit | Автоматические тесты |

Для сборки нужен Windows 10/11 и .NET 9 SDK. Docker Desktop требуется для запуска PostgreSQL через `docker compose`.

## Быстрый запуск

Запусти демо-режим из корня проекта. Если переменная `LIBRARY_DB_CONNECTION` не задана, приложение создаст локальную SQLite-базу и заполнит её примерами при первом старте.

```powershell
dotnet run --project src/LibraryManager.App/LibraryManager.App.csproj
```

Файл локальной базы хранится в `%LOCALAPPDATA%\LibraryManager\library.db`.

## Подключение PostgreSQL

Подробная инструкция по установке PostgreSQL, ролям, созданию базы и миграциям находится в [инструкции по PostgreSQL](docs/guides/database-setup.md).

Для запуска через Docker Compose скопируй `.env.example` в `.env.local`, замени оба шаблонных пароля разными надёжными значениями и выполни сценарий:

```powershell
Copy-Item .env.example .env.local
# Отредактируй .env.local и задай два уникальных пароля
.\scripts\run-library.ps1
```

Для загрузки демонстрационных данных используй `.\scripts\run-library.ps1 -LoadSampleData`. Пароли и локальные файлы `.env.local` не добавляются в Git.

## Сборка и тесты

```powershell
dotnet restore LibraryManager.sln
dotnet build LibraryManager.sln
dotnet test LibraryManager.sln
```

Последняя локальная проверка прошла успешно: **22 теста**.

## Сборка для преподавателя

[Скачать автономную сборку](https://github.com/zenamozlakov-cpu/library-manager/releases/latest/download/LibraryManager-Teacher.zip) · [Инструкция по запуску](docs/guides/teacher-run.md)

Распакуйте ZIP на Windows 10/11 x64 и запустите `LibraryManager.App.exe`. Устанавливать .NET, PostgreSQL или Docker не требуется. Приложение создаст локальную базу и демонстрационные записи при первом запуске.

Локальный EXE этой сборки лежит в `artifacts/TeacherPackage/LibraryManager.App.exe`. В скачанном ZIP он находится в корне архива после распаковки.

## Структура проекта

- `src/LibraryManager.App` — WPF-интерфейс и запуск приложения.
- `src/LibraryManager.Core` — сущности, контракты и правила библиотеки.
- `src/LibraryManager.Infrastructure` — EF Core, PostgreSQL и операции с данными.
- `src/LibraryManager.Infrastructure/Migrations` — миграции базы данных.
- `tests/LibraryManager.Tests` — модульные тесты.
- `database` — схема, миграционные и демонстрационные SQL-скрипты.
- `scripts` — PowerShell-сценарий запуска.
- `docs/guides` — инструкции по PostgreSQL и запуску для преподавателя.
- `docs/screenshots` — изображения интерфейса для этого README.