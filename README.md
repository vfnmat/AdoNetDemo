# AdoNetDemo — Аниме-трекер (C# + Npgsql)

Консольное приложение на C# (.NET) для учёта аниме с подключением к PostgreSQL.

## Запуск
1. Скопируйте `appsettings.example.json` в `appsettings.json` и укажите пароль от БД (либо задайте переменную окружения `ANIMETRACKER_CONN`).
2. Соберите проект: `dotnet build`
3. Запустите: `dotnet run`
