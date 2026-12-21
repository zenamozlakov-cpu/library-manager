# Запуск для преподавателя

## Скачать и запустить

1. Скачайте [LibraryManager-Teacher.zip](https://github.com/zenamozlakov-cpu/library-manager/releases/latest/download/LibraryManager-Teacher.zip).
2. Распакуйте архив в отдельную папку на компьютере с Windows 10/11 x64.
3. Запустите `LibraryManager.App.exe` двойным щелчком.

В папке проекта EXE находится по пути `artifacts/TeacherPackage/LibraryManager.App.exe`. После распаковки релизного ZIP он находится в корне выбранной папки.

Устанавливать .NET, PostgreSQL, pgAdmin или Docker не нужно. При первом запуске приложение создаст локальную базу и добавит демонстрационные записи.

## Где хранятся данные

База находится в профиле текущего пользователя Windows по адресу `%LOCALAPPDATA%\LibraryManager\library.db`. Повторный запуск использует эту же базу.

Чтобы перенести базу, закройте приложение и скопируйте файл `library.db` на другой компьютер в такую же папку профиля. Не удаляйте базу, если сохранённые данные нужны.

## Состав архива

В ZIP находятся `LibraryManager.App.exe` и текстовый файл `README-ЗАПУСК.txt`. Исходный проект и инструкция по запуску PostgreSQL доступны в [основном README](../../README.md) и [инструкции по PostgreSQL](database-setup.md).