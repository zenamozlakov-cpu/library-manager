# Полная инструкция: создать PostgreSQL и подключить библиотеку

Вернуться к [основному README](../../README.md).

Инструкция для Windows 10/11 и проекта «Система управления библиотекой». Приложение написано на **C# / WPF, .NET 9**, доступ к базе — через **Entity Framework Core и Npgsql**. Подходит PostgreSQL **18** в установленном на компьютере сервере; pgAdmin — графический инструмент для управления этим сервером.

> Если PostgreSQL 18 уже установлен и виден в pgAdmin, используйте раздел **«Настройка через pgAdmin и PostgreSQL 18»** ниже. Docker для этого не нужен. Docker Compose в проекте запускает отдельный PostgreSQL 17 контейнер — это необязательный альтернативный способ.

## 1. Что потребуется

Установите:

1. **.NET 9 SDK для Windows** — скачайте с [dotnet.microsoft.com/download/dotnet/9.0](https://dotnet.microsoft.com/download/dotnet/9.0). В установщике нужен .NET SDK; отдельный Windows Desktop Runtime обычно устанавливается вместе с SDK.
2. **Docker Desktop для Windows** — нужен только если выберете альтернативный запуск PostgreSQL в контейнере; при установленном PostgreSQL 18 через pgAdmin Docker не требуется.
3. (Необязательно) **Visual Studio 2022** с компонентом «Разработка классических приложений .NET», если хотите открывать решение через IDE.

Проверьте SDK и Docker в PowerShell:

```powershell
dotnet --version
docker --version
docker compose version
```

Первая команда должна показать версию `9.x`. Docker-команды должны вывести версии, а не ошибку «команда не найдена».

Откройте PowerShell **в корне проекта** — в папке, где лежат `LibraryManager.sln`, `README.md` и `docker-compose.yml`. Если PowerShell запущен в другом каталоге:

```powershell
Set-Location 'C:\путь\к\проекту'
```

## 2. Для вашей конфигурации: pgAdmin + PostgreSQL 18

`pgAdmin` — программа для управления сервером; сама база работает в установленном PostgreSQL 18. Для этого способа Docker не нужен.

### Шаг 1. Подключитесь к серверу в pgAdmin

Откройте pgAdmin и подключитесь к серверу PostgreSQL 18. Если сервер ещё не добавлен: **Register → Server…**. На вкладке **General** задайте имя, например `PostgreSQL 18`. На вкладке **Connection** укажите данные сервера: обычно **Host name/address** `localhost`, **Port** `5432`, **Maintenance database** `postgres`, **Username** `postgres` и пароль, заданный при установке PostgreSQL. Нажмите **Save**.

Если у вас уже есть сохранённое подключение, используйте его. В следующих примерах предполагается адрес `localhost:5432`; если в pgAdmin указан другой адрес или порт, замените их в строках подключения.

### Шаг 2. Создайте пользователей БД

В дереве слева раскройте сервер, щёлкните правой кнопкой **Login/Group Roles → Create → Login/Group Role…**.

Создайте роль `library_admin`:

- вкладка **General** → **Name**: `library_admin`;
- вкладка **Definition** → задайте пароль и сохраните его;
- вкладка **Privileges** → **Can login?**: `Yes`; остальные расширенные права (суперпользователь, создание ролей и т. п.) не включайте.

Так же создайте роль `library_app` с собственным отдельным паролем и **Can login? = Yes**. Не включайте ей права суперпользователя или создания базы/ролей. Пароли понадобятся на шаге 4.

### Шаг 3. Создайте базу и выдайте права приложению

В дереве pgAdmin щёлкните правой кнопкой **Databases → Create → Database…**. На вкладке **General** укажите имя `library_manager`, в поле **Owner** выберите `library_admin` и нажмите **Save**.

Откройте **Tools → Query Tool** именно для базы `library_manager`, подключившись администратором (обычно `postgres`). Выполните запрос и нажмите ▶ **Execute**:

```sql
GRANT CONNECT ON DATABASE library_manager TO library_app;
GRANT USAGE ON SCHEMA public TO library_app;
ALTER DEFAULT PRIVILEGES FOR ROLE library_admin IN SCHEMA public
  GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO library_app;
ALTER DEFAULT PRIVILEGES FOR ROLE library_admin IN SCHEMA public
  GRANT USAGE, SELECT ON SEQUENCES TO library_app;
```

Эти права позволят приложению читать и изменять данные, которые позже создаст миграция. Не запускайте вручную `database/schema.sql`: таблицы создаст EF Core.

### Шаг 4. Примените миграцию и запустите приложение

Откройте PowerShell в корне проекта (где находится `LibraryManager.sln`). Задайте строки подключения с паролями ролей:

```powershell
$env:LIBRARY_MIGRATION_CONNECTION = 'Host=localhost;Port=5432;Database=library_manager;Username=library_admin;Password=ПАРОЛЬ_LIBRARY_ADMIN'
$env:LIBRARY_DB_CONNECTION = 'Host=localhost;Port=5432;Database=library_manager;Username=library_app;Password=ПАРОЛЬ_LIBRARY_APP'
```

Подставьте реальные пароли. Затем в том же окне PowerShell выполните:

```powershell
dotnet tool restore
dotnet ef database update --project src/LibraryManager.Infrastructure/LibraryManager.Infrastructure.csproj --startup-project src/LibraryManager.App/LibraryManager.App.csproj
dotnet run --project src/LibraryManager.App/LibraryManager.App.csproj
```

Миграция создаст таблицы базы `library_manager` от имени `library_admin`; WPF-приложение подключится к той же базе как `library_app`. Переменные окружения действуют только в текущем PowerShell. При следующем запуске задайте их заново.

Не используйте пароль администратора `postgres` в строке подключения приложения.

## 2. Альтернативный вариант: создать БД через Docker Compose

### Шаг 1. Создайте файл с паролями

В PowerShell, из корня проекта:

```powershell
Copy-Item .env.example .env.local
notepad .env.local
```

В `.env.local` замените оба шаблонных значения на **разные, длинные и случайные пароли**:

```dotenv
POSTGRES_ADMIN_PASSWORD=сюда_свой_длинный_пароль_администратора
LIBRARY_APP_PASSWORD=сюда_другой_длинный_пароль_приложения
```

Сохраните файл. Не публикуйте и не отправляйте его: `.env.local` исключён из Git. Для простоты используйте латинские буквы и цифры без пробелов и кавычек. Не оставляйте значения `replace-with-...` из примера.

Здесь два пароля намеренно разные:

- `POSTGRES_ADMIN_PASSWORD` — учётная запись `library_admin`; нужна для применения миграций, то есть создания и обновления структуры таблиц.
- `LIBRARY_APP_PASSWORD` — учётная запись `library_app`; под ней программа читает и изменяет записи. У неё нет прав администратора схемы.

### Шаг 2. Запустите программу

```powershell
.\scripts\run-library.ps1
```

При первом запуске скрипт:

1. загружает значения из `.env.local` в окружение текущего процесса;
2. запускает контейнер PostgreSQL через Docker Compose;
3. создаёт базу `library_manager` и роль приложения `library_app`;
4. восстанавливает локальный инструмент `dotnet-ef`;
5. применяет миграции Entity Framework Core (создаёт таблицы и индексы);
6. запускает WPF-приложение с ролью `library_app`.

Первый запуск может занять несколько минут: Docker скачает образ PostgreSQL, а .NET восстановит пакеты. Не закрывайте PowerShell до завершения запуска. Окно приложения можно закрыть обычным способом; контейнер БД продолжит работать.

### Шаг 3. (Необязательно) добавьте демонстрационные данные

Чтобы при запуске добавить пример книги, автора, жанра и читателя, выполните вместо команды из шага 2:

```powershell
.\scripts\run-library.ps1 -LoadSampleData
```

SQL-скрипт не дублирует примерную книгу, автора и жанр при повторном запуске, но каждый раз добавляет нового демонстрационного читателя. Запускайте его в учебной базе, если такое поведение подходит.

### Шаг 4. Остановите и снова запустите базу

Остановить контейнер, не удаляя данные:

```powershell
docker compose stop
```

Снова запустить:

```powershell
docker compose start
```

Или запустить весь процесс (проверка/старт БД, миграции, приложение) ещё раз:

```powershell
.\scripts\run-library.ps1
```

## 3. Что именно создаётся в базе

PostgreSQL работает в Docker-контейнере `library-manager-db`. Внутри него создаётся база `library_manager` и две роли:

| Роль | Для чего используется | Права |
|---|---|---|
| `library_admin` | Применение миграций и управление структурой БД | Владелец базы и создаваемых миграциями объектов |
| `library_app` | Обычная работа WPF-программы | Чтение, добавление, изменение и удаление данных; без управления схемой |

Данные PostgreSQL хранятся в именованном Docker-томе `library-manager-data`, а не только внутри контейнера. Остановка или пересоздание контейнера сама по себе этот том не удаляет.

Миграции создают таблицы `books`, `authors`, `genres`, `book_authors`, `readers`, `loans`, `reservations` и `audit_entries`, а также ограничения и индексы. Файл `database/schema.sql` содержит SQL-описание начальной схемы для ручного развёртывания. **Не выполняйте `schema.sql` перед миграцией на той же пустой БД**: миграция сама создаёт эти таблицы. Для обычной настройки выберите один путь — рекомендуемый EF Core.

## 4. Подключение к уже работающему PostgreSQL

Приложение берёт строку подключения из переменной окружения `LIBRARY_DB_CONNECTION`. Формат для PostgreSQL:

```text
Host=имя_сервера;Port=5432;Database=library_manager;Username=library_app;Password=пароль
```

Для локального сервера укажите `Host=localhost`; для удалённого — имя или адрес сервера. Порт по умолчанию — `5432`, но укажите порт, заданный при установке PostgreSQL.

Пример запуска приложения из PowerShell (подставьте настоящий пароль приложения):

```powershell
$env:LIBRARY_DB_CONNECTION = 'Host=localhost;Port=5432;Database=library_manager;Username=library_app;Password=ВАШ_ПАРОЛЬ'
dotnet run --project src/LibraryManager.App/LibraryManager.App.csproj
```

Эта команда задаёт переменную только для текущего окна PowerShell. После его закрытия значение исчезнет. Не сохраняйте настоящий пароль в исходном коде и не отправляйте его в переписке.

При запуске программа проверяет доступность PostgreSQL. Если таблиц ещё нет, сначала выполните миграцию по следующему разделу. Приложение не создаёт структуру базы автоматически.

## 5. Установка PostgreSQL без Docker (необязательно)

Этот вариант нужен, если PostgreSQL уже установлен на компьютере или его предоставляет администратор. Вам понадобятся сервер PostgreSQL, утилита `psql` (обычно устанавливается вместе с сервером) и доступ администратора PostgreSQL для однократного создания ролей и базы.

### Шаг 1. Создайте роли и пустую базу

Откройте PowerShell и подключитесь к серверу под администратором PostgreSQL, обычно `postgres`:

```powershell
psql -U postgres -d postgres
```

Введите пароль администратора, когда `psql` запросит его. В открывшейся консоли `psql` выполните команды по очереди. Для ввода паролей используйте команду `\password`: она попросит ввести пароль дважды и не показывает введённые символы.

```sql
CREATE ROLE library_admin LOGIN;
\password library_admin
CREATE ROLE library_app LOGIN;
\password library_app
CREATE DATABASE library_manager OWNER library_admin;
\connect library_manager
GRANT CONNECT ON DATABASE library_manager TO library_app;
GRANT USAGE ON SCHEMA public TO library_app;
ALTER DEFAULT PRIVILEGES FOR ROLE library_admin IN SCHEMA public
  GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO library_app;
ALTER DEFAULT PRIVILEGES FOR ROLE library_admin IN SCHEMA public
  GRANT USAGE, SELECT ON SEQUENCES TO library_app;
```

Команды `\password` и `\connect` — специальные команды `psql`, поэтому их вводят в консоли `psql`, а не в окне SQL-запроса pgAdmin. Если база и роли уже существуют, не создавайте их повторно: убедитесь, что `library_admin` сможет применять миграции, а `library_app` имеет указанные права.

Чтобы выйти из `psql`, выполните:

```text
\q
```

### Шаг 2. Задайте строки подключения

В новом окне PowerShell задайте обе строки подключения. Укажите пароли, которые назначили соответствующим ролям:

```powershell
$env:LIBRARY_MIGRATION_CONNECTION = 'Host=localhost;Port=5432;Database=library_manager;Username=library_admin;Password=ПАРОЛЬ_АДМИНИСТРАТОРА_БД'
$env:LIBRARY_DB_CONNECTION = 'Host=localhost;Port=5432;Database=library_manager;Username=library_app;Password=ПАРОЛЬ_ПРИЛОЖЕНИЯ'
```

`LIBRARY_MIGRATION_CONNECTION` используется только для обновления схемы. `LIBRARY_DB_CONNECTION` — строка подключения самой программы.

### Шаг 3. Создайте таблицы миграцией и запустите программу

Выполняйте команды из корня проекта и в том же окне PowerShell, где установлены переменные:

```powershell
dotnet tool restore
dotnet ef database update --project src/LibraryManager.Infrastructure/LibraryManager.Infrastructure.csproj --startup-project src/LibraryManager.App/LibraryManager.App.csproj
dotnet run --project src/LibraryManager.App/LibraryManager.App.csproj
```

Для последующих обновлений структуры достаточно повторить команду `dotnet ef database update` с правильно заданным `LIBRARY_MIGRATION_CONNECTION`.

## 6. Тестовые данные вручную

После того как миграция создала таблицы, в PowerShell задайте строку приложения (если ещё не задана) и выполните:

```powershell
$env:LIBRARY_DB_CONNECTION = 'Host=localhost;Port=5432;Database=library_manager;Username=library_app;Password=ВАШ_ПАРОЛЬ'
psql $env:LIBRARY_DB_CONNECTION --set=ON_ERROR_STOP=1 --file=database/sample-data.sql
```

SQL-скрипт добавляет примерные записи. Не запускайте этот шаг до миграции. В Docker-варианте используйте проще `-LoadSampleData` при запуске программы.

## 7. Резервная копия и хранение данных

Для Docker-установки можно сделать логическую резервную копию базы командой `pg_dump`, если клиентские инструменты PostgreSQL доступны в PowerShell:

```powershell
pg_dump --host localhost --port 5432 --username library_admin --format custom --file library_manager.backup library_manager
```

`pg_dump` запросит пароль роли. Для восстановления в **новую пустую базу** после создания ролей и БД:

```powershell
pg_restore --host localhost --port 5432 --username library_admin --dbname library_manager --no-owner library_manager.backup
```

Перед восстановлением в существующую базу сделайте отдельную копию данных и убедитесь, что выбрана правильная БД: восстановление может изменить её содержимое. Храните копию отдельно от компьютера/тома с PostgreSQL и периодически проверяйте восстановление на тестовой базе.

> Не используйте `docker compose down --volumes` для обычной остановки или перезапуска. Флаг `--volumes` удаляет том PostgreSQL с данными. Не удаляйте том `library-manager-data`, пока не убедились в наличии пригодной резервной копии и не приняли решение уничтожить данные.

## 8. Частые проблемы

### `LIBRARY_DB_CONNECTION` не задана

Если используете PostgreSQL 18 через pgAdmin, откройте PowerShell в корне проекта, задайте `LIBRARY_DB_CONNECTION` по примеру в разделе 2 и запустите приложение командой из шага 4 этого раздела. Скрипт `scripts/run-library.ps1` нужен только для варианта Docker.

### Не удаётся подключиться к PostgreSQL

Проверьте, что Docker Desktop запущен, порт `5432` свободен и контейнер работает:

```powershell
docker compose ps
docker compose logs postgres
```

Проверьте адрес, порт, имя базы, имя пользователя и пароль в строке подключения. Для сервера pgAdmin убедитесь, что запущена служба PostgreSQL 18 и в строке указан её фактический **Host** и **Port**; для Docker проверьте состояние контейнера командами выше. При подключении к удалённому серверу также проверьте сетевой доступ и правила межсетевого экрана.

### `password authentication failed`

Пароль в `.env.local` должен совпадать с паролем уже созданной роли в PostgreSQL. Скрипты начальной настройки контейнера выполняются **только при первом создании пустого хранилища**. Если пароль поменяли после первоначального запуска, изменение `.env.local` само по себе не меняет пароль роли внутри существующей БД. Измените пароль роли в PostgreSQL или проверьте, что используете прежний пароль; не удаляйте том, если в нём есть нужные данные.

### `permission denied` при применении миграции

Миграции запускаются с `library_admin`, а не с ограниченной ролью приложения. Проверьте, что `LIBRARY_MIGRATION_CONNECTION` указывает на `library_admin` и что эта роль имеет права владельца/создателя схемы. Не выдавайте приложению права суперпользователя.

### Таблицы не найдены или уже существуют

Сначала запустите миграцию `dotnet ef database update`. Если таблицы уже создавались вручную через `database/schema.sql`, не запускайте начальную миграцию поверх них: выберите чистую пустую базу или отдельно согласуйте перенос/фиксацию существующей схемы. Не удаляйте рабочую базу ради устранения ошибки без резервной копии.

### `dotnet ef` не найден

Из корня проекта выполните:

```powershell
dotnet tool restore
```

Проверьте наличие SDK командой `dotnet --version`.

## 9. Краткая памятка по файлам

- `.env.example` — шаблон имён переменных, без действующих паролей.
- `.env.local` — локальные пароли для Docker-запуска; не добавляется в Git.
- `docker-compose.yml` — запуск PostgreSQL и хранение данных в Docker-томе.
- `scripts/run-library.ps1` — самый простой полный запуск для Windows.
- `database/01-create-app-role.sh` — создание ограниченной роли приложения при первом запуске Docker-БД.
- `database/create-database.psql` — сценарий создания ролей и базы для ручного развёртывания через `psql`.
- `src/LibraryManager.Infrastructure/Migrations` — версиями хранимая структура БД; миграции применяются командой `dotnet ef database update`.
- `database/schema.sql` — эквивалентное описание исходной схемы для ручного применения вместо миграции.
- `database/sample-data.sql` — необязательные демонстрационные записи.
