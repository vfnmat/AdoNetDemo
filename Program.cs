using System.Text.Json;
using Npgsql;

string connString = LoadConnectionString();

using var conn = new NpgsqlConnection(connString);
conn.Open();

// Создание таблицы anime (добавили колонку user_comment для заметок)
Vipolnit(conn, """
    CREATE TABLE IF NOT EXISTS anime (
        id SERIAL PRIMARY KEY,
        title_ru TEXT NOT NULL UNIQUE,
        title_en TEXT NOT NULL,
        total_seasons INT DEFAULT 1,
        total_episodes INT DEFAULT 0,
        rating INT DEFAULT NULL,
        status TEXT DEFAULT 'unwatched',
        current_season INT DEFAULT 0,
        current_episode INT DEFAULT 0,
        user_comment TEXT DEFAULT NULL
    );
""");

// На случай, если таблица уже была создана без колонки user_comment, добавляем её
Vipolnit(conn, "ALTER TABLE anime ADD COLUMN IF NOT EXISTS user_comment TEXT DEFAULT NULL;");

while (true)
{
    Console.Clear();
    Console.WriteLine("\u001b[32m=====================================\u001b[0m");
    Console.WriteLine("\u001b[32m          МОЙ АНИМЕ-ТРЕКЕР           \u001b[0m");
    Console.WriteLine("\u001b[32m=====================================\u001b[0m");
    Console.WriteLine("1. Показать всё аниме");
    Console.WriteLine("2. Показать те, что смотрю сейчас");
    Console.WriteLine("3. Показать просмотренные");
    Console.WriteLine("4. Показать непросмотренные");
    Console.WriteLine("5. Изменить статус / прогресс аниме");
    Console.WriteLine("6. Добавить новое аниме (по одному)");
    Console.WriteLine("7. Поиск по ID");
    Console.WriteLine("8. Удалить аниме");
    Console.WriteLine("9. Массовый импорт (вставить список)");
    Console.WriteLine("0. Выход");
    Console.WriteLine("\u001b[32m=====================================\u001b[0m");
    Console.Write("Выберите действие: ");

    string? choice = Console.ReadLine()?.Trim();

    switch (choice)
    {
        case "1": PokazatAnime(conn, "all"); break;
        case "2": PokazatAnime(conn, "watching"); break;
        case "3": PokazatAnime(conn, "watched"); break;
        case "4": PokazatAnime(conn, "unwatched"); break;
        case "5": IzmenitStatus(conn); break;
        case "6": DobavitAnime(conn); break;
        case "7": PoiskPoId(conn); break;
        case "8": UdalitAnime(conn); break;
        case "9": MassovyImport(conn); break;
        case "0": return;
        default:
            Console.WriteLine("Неверный ввод. Нажмите Enter...");
            Console.ReadLine();
            break;
    }
}

static string LoadConnectionString()
{
    string? envConn = Environment.GetEnvironmentVariable("ANIMETRACKER_CONN");
    if (!string.IsNullOrWhiteSpace(envConn))
        return envConn;

    string[] candidates =
    [
        "appsettings.json",
        Path.Combine(AppContext.BaseDirectory, "appsettings.json")
    ];

    foreach (string path in candidates)
    {
        if (!File.Exists(path)) continue;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (doc.RootElement.TryGetProperty("ConnectionStrings", out var cs) &&
            cs.TryGetProperty("Default", out var defVal))
        {
            string? val = defVal.GetString();
            if (!string.IsNullOrWhiteSpace(val))
                return val;
        }
    }

    throw new InvalidOperationException(
        "Не найдена строка подключения. Создайте appsettings.json по примеру appsettings.example.json или задайте ANIMETRACKER_CONN.");
}

static void Vipolnit(NpgsqlConnection conn, string sql)
{
    using var cmd = new NpgsqlCommand(sql, conn);
    cmd.ExecuteNonQuery();
}

static void PokazatSpisok(NpgsqlConnection conn)
{
    using var cmd = new NpgsqlCommand("SELECT id, title_ru FROM anime ORDER BY id", conn);
    using var reader = cmd.ExecuteReader();
    Console.WriteLine("\n--- Список ID и названий ---");
    while (reader.Read())
    {
        string title = reader.GetString(1);
        if (title.Length > 50) title = title[..47] + "...";
        Console.WriteLine($"{reader.GetInt32(0),-4} | {title}");
    }
    Console.WriteLine("-----------------------------\n");
}

static bool CheckIdExists(NpgsqlConnection conn, int id)
{
    using var cmd = new NpgsqlCommand("SELECT 1 FROM anime WHERE id = @id", conn);
    cmd.Parameters.AddWithValue("id", id);
    return cmd.ExecuteScalar() != null;
}

static void PokazatAnime(NpgsqlConnection conn, string filterStatus)
{
    Console.Clear();

    Console.WriteLine("Как отсортировать список?");
    Console.WriteLine("1. По алфавиту (А-Я)");
    Console.WriteLine("2. По порядку добавления (ID)");
    Console.WriteLine("0. Назад (Отмена)");
    Console.Write("Ваш выбор (по умолчанию 1): ");

    string? sortChoice = Console.ReadLine()?.Trim();
    if (sortChoice == "0") return;

    string orderBy = (sortChoice == "2") ? "ORDER BY id ASC" : "ORDER BY title_ru ASC";
    string baseSql = "SELECT id, title_ru, total_episodes, current_episode, rating, status, user_comment FROM anime";
    string whereClause = filterStatus == "all" ? "" : "WHERE status = @status";
    string sql = $"{baseSql} {whereClause} {orderBy}";

    using var cmd = new NpgsqlCommand(sql, conn);
    if (filterStatus != "all") cmd.Parameters.AddWithValue("status", filterStatus);

    using var reader = cmd.ExecuteReader();

    Console.Clear();
    Console.WriteLine($"\u001b[32m{"ID",-4} | {"Название",-40} | {"Прогресс",-13} | {"Оценка",-6} | Статус\u001b[0m");
    Console.WriteLine("-------------------------------------------------------------------------------------------");

    bool hasData = false;
    while (reader.Read())
    {
        hasData = true;
        int id = reader.GetInt32(0);
        string title = reader.GetString(1);
        if (title.Length > 40) title = title[..37] + "...";

        int totalEp = reader.GetInt32(2);
        int currentEp = reader.GetInt32(3);
        int rating = reader.IsDBNull(4) ? 0 : reader.GetInt32(4);
        string status = reader.GetString(5);

        string comment = reader.IsDBNull(6) ? "" : reader.GetString(6);
        string noteIndicator = string.IsNullOrWhiteSpace(comment) ? "" : " [+]";

        string totalStr = totalEp == 0 ? "?" : totalEp.ToString();
        string ratingStr = rating == 0 ? "-" : rating.ToString();
        string progressStr = $"{currentEp} из {totalStr}";

        string statusRu = status switch
        {
            "watching" => "Смотрю",
            "watched" => "Просмотрено",
            _ => "Не начато"
        };

        Console.WriteLine($"{id,-4} | {title,-40} | {progressStr,-13} | {ratingStr,-6} | {statusRu}{noteIndicator}");
    }

    if (!hasData) Console.WriteLine("Список пуст.");

    Console.WriteLine("\nНажмите Enter, чтобы вернуться в меню...");
    Console.ReadLine();
}

static void IzmenitStatus(NpgsqlConnection conn)
{
    Console.Clear();
    PokazatSpisok(conn);

    Console.Write("Введите ID аниме (или 0 для отмены): ");
    string? idInput = Console.ReadLine()?.Trim();
    if (string.IsNullOrWhiteSpace(idInput) || idInput == "0" || !int.TryParse(idInput, out int id)) return;

    if (!CheckIdExists(conn, id))
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"\nОшибка! Аниме с ID {id} не существует.");
        Console.ResetColor();
        Console.WriteLine("Нажмите Enter...");
        Console.ReadLine();
        return;
    }

    Console.WriteLine("Что изменить?");
    Console.WriteLine("1. Изменить серию (сейчас смотрю)");
    Console.WriteLine("2. Изменить сезон (и начать серию с 1)");
    Console.WriteLine("3. Завершить просмотр (поставить оценку и заметку)");
    Console.WriteLine("0. Назад");
    Console.Write("Ваш выбор: ");
    string? action = Console.ReadLine()?.Trim();

    if (action == "0" || string.IsNullOrWhiteSpace(action)) return;

    if (action == "1")
    {
        Console.Write("Введите новую серию (0 для отмены): ");
        string? epInput = Console.ReadLine()?.Trim();
        if (epInput == "0" || string.IsNullOrWhiteSpace(epInput)) return;

        if (int.TryParse(epInput, out int ep))
        {
            using var cmd = new NpgsqlCommand("UPDATE anime SET status = 'watching', current_episode = @ep WHERE id = @id", conn);
            cmd.Parameters.AddWithValue("ep", ep);
            cmd.Parameters.AddWithValue("id", id);
            cmd.ExecuteNonQuery();
            Console.WriteLine("Серия обновлена!");
        }
    }
    else if (action == "2")
    {
        Console.Write("Введите новый сезон (0 для отмены): ");
        string? seasonInput = Console.ReadLine()?.Trim();
        if (seasonInput == "0" || string.IsNullOrWhiteSpace(seasonInput)) return;

        if (int.TryParse(seasonInput, out int season))
        {
            using var cmd = new NpgsqlCommand("UPDATE anime SET status = 'watching', current_season = @season, current_episode = 1 WHERE id = @id", conn);
            cmd.Parameters.AddWithValue("season", season);
            cmd.Parameters.AddWithValue("id", id);
            cmd.ExecuteNonQuery();
            Console.WriteLine("Сезон обновлен, серия сброшена на 1!");
        }
    }
    else if (action == "3")
    {
        Console.Write("Оцените аниме от 1 до 10 (0 для отмены): ");
        string? rateInput = Console.ReadLine()?.Trim();
        if (rateInput == "0" || string.IsNullOrWhiteSpace(rateInput)) return;

        if (int.TryParse(rateInput, out int rate) && rate >= 1 && rate <= 10)
        {
            Console.Write("Оставить заметку для себя? (Enter - пропустить): ");
            string userComment = Console.ReadLine()?.Trim() ?? "";
            object commentParam = string.IsNullOrWhiteSpace(userComment) ? DBNull.Value : userComment;

            using var cmd = new NpgsqlCommand("""
                UPDATE anime
                SET status = 'watched', rating = @rate, user_comment = @comment,
                    current_episode = CASE WHEN total_episodes > 0 THEN total_episodes ELSE current_episode END
                WHERE id = @id
            """, conn);
            cmd.Parameters.AddWithValue("rate", rate);
            cmd.Parameters.AddWithValue("comment", commentParam);
            cmd.Parameters.AddWithValue("id", id);
            cmd.ExecuteNonQuery();
            Console.WriteLine("Поздравляю с просмотром! Оценка и заметка сохранены.");
        }
        else
        {
            Console.WriteLine("Оценка должна быть от 1 до 10.");
        }
    }

    Console.WriteLine("Нажмите Enter...");
    Console.ReadLine();
}

static void DobavitAnime(NpgsqlConnection conn)
{
    Console.Clear();
    Console.WriteLine("--- Добавление нового аниме ---");
    Console.WriteLine("(Введите 0 на любом шаге, чтобы отменить)");

    Console.Write("Название на русском: ");
    string titleRu = Console.ReadLine()?.Trim() ?? "";
    if (titleRu == "0") return;

    Console.Write("Название на английском: ");
    string titleEn = Console.ReadLine()?.Trim() ?? "";
    if (titleEn == "0") return;

    string checkSql = "SELECT id, title_ru, title_en FROM anime WHERE title_ru ILIKE @ru OR title_en ILIKE @en";
    using var checkCmd = new NpgsqlCommand(checkSql, conn);
    checkCmd.Parameters.AddWithValue("ru", titleRu);
    checkCmd.Parameters.AddWithValue("en", titleEn);

    using var reader = checkCmd.ExecuteReader();
    if (reader.Read())
    {
        int existingId = reader.GetInt32(0);
        string existingRu = reader.GetString(1);
        string existingEn = reader.GetString(2);

        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"\nОшибка! Такое аниме уже есть в базе под ID: {existingId}");
        Console.WriteLine($"Совпадение по названию: {existingRu} / {existingEn}");
        Console.ResetColor();

        Console.WriteLine("\nНажмите Enter...");
        Console.ReadLine();
        return;
    }
    reader.Close();

    Console.Write("Всего сезонов (по умолчанию 1, 0 для отмены): ");
    string? seasonsInput = Console.ReadLine()?.Trim();
    if (seasonsInput == "0") return;
    int.TryParse(seasonsInput, out int seasons);
    if (seasons == 0 && seasonsInput != "0") seasons = 1;

    Console.Write("Всего серий (если неизвестно, введите 0): ");
    string? episodesInput = Console.ReadLine()?.Trim();
    int.TryParse(episodesInput, out int episodes);

    string insertSql = "INSERT INTO anime (title_ru, title_en, total_seasons, total_episodes) VALUES (@ru, @en, @s, @e)";
    using var insertCmd = new NpgsqlCommand(insertSql, conn);
    insertCmd.Parameters.AddWithValue("ru", titleRu);
    insertCmd.Parameters.AddWithValue("en", titleEn);
    insertCmd.Parameters.AddWithValue("s", seasons);
    insertCmd.Parameters.AddWithValue("e", episodes);
    insertCmd.ExecuteNonQuery();

    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("\nАниме успешно добавлено!");
    Console.ResetColor();
    Console.WriteLine("Нажмите Enter...");
    Console.ReadLine();
}

static void PoiskPoId(NpgsqlConnection conn)
{
    Console.Clear();
    PokazatSpisok(conn);

    Console.Write("Введите ID аниме (или 0 для отмены): ");
    string? input = Console.ReadLine()?.Trim();
    if (input == "0" || string.IsNullOrWhiteSpace(input) || !int.TryParse(input, out int id)) return;

    if (!CheckIdExists(conn, id))
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"\nОшибка! Аниме с ID {id} не существует.");
        Console.ResetColor();
        Console.WriteLine("Нажмите Enter...");
        Console.ReadLine();
        return;
    }

    string sql = "SELECT id, title_ru, title_en, total_episodes, current_episode, rating, status, user_comment FROM anime WHERE id = @id";
    using var cmd = new NpgsqlCommand(sql, conn);
    cmd.Parameters.AddWithValue("id", id);

    using var reader = cmd.ExecuteReader();
    if (reader.Read())
    {
        string titleRu = reader.GetString(1);
        string titleEn = reader.GetString(2);
        int totalEp = reader.GetInt32(3);
        int currentEp = reader.GetInt32(4);
        int rating = reader.IsDBNull(5) ? 0 : reader.GetInt32(5);
        string status = reader.GetString(6);
        string userComment = reader.IsDBNull(7) ? "(нет заметки)" : reader.GetString(7);

        string totalStr = totalEp == 0 ? "?" : totalEp.ToString();
        string ratingStr = rating == 0 ? "-" : rating.ToString();
        string statusRu = status switch { "watching" => "Смотрю", "watched" => "Просмотрено", _ => "Не начато" };

        Console.WriteLine("\n\u001b[32m--- Результат поиска ---\u001b[0m");
        Console.WriteLine($"ID: {id}");
        Console.WriteLine($"Название (RU): {titleRu}");
        Console.WriteLine($"Название (EN): {titleEn}");
        Console.WriteLine($"Прогресс: {currentEp} из {totalStr}");
        Console.WriteLine($"Оценка: {ratingStr}");
        Console.WriteLine($"Статус: {statusRu}");
        Console.WriteLine($"Заметка: {userComment}");
    }

    Console.WriteLine("\nНажмите Enter...");
    Console.ReadLine();
}

static void UdalitAnime(NpgsqlConnection conn)
{
    Console.Clear();
    PokazatSpisok(conn);

    Console.Write("Введите ID аниме для удаления (или 0 для отмены): ");
    string? input = Console.ReadLine()?.Trim();
    if (input == "0" || string.IsNullOrWhiteSpace(input) || !int.TryParse(input, out int id)) return;

    using var checkCmd = new NpgsqlCommand("SELECT title_ru FROM anime WHERE id = @id", conn);
    checkCmd.Parameters.AddWithValue("id", id);
    var titleObj = checkCmd.ExecuteScalar();

    if (titleObj == null)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"\nОшибка! Аниме с ID {id} не существует.");
        Console.ResetColor();
        Console.WriteLine("Нажмите Enter...");
        Console.ReadLine();
        return;
    }

    string title = titleObj.ToString() ?? "";
    Console.Write($"\nВы уверены, что хотите удалить '{title}'? (y/n): ");
    string? confirm = Console.ReadLine()?.Trim().ToLower();

    if (confirm == "y")
    {
        using var delCmd = new NpgsqlCommand("DELETE FROM anime WHERE id = @id", conn);
        delCmd.Parameters.AddWithValue("id", id);
        delCmd.ExecuteNonQuery();

        using var resetSeqCmd = new NpgsqlCommand("SELECT setval(pg_get_serial_sequence('anime', 'id'), coalesce(max(id),0) + 1, false) FROM anime", conn);
        resetSeqCmd.ExecuteNonQuery();

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("\nАниме успешно удалено!");
        Console.ResetColor();
    }
    else
    {
        Console.WriteLine("\nУдаление отменено.");
    }

    Console.WriteLine("Нажмите Enter...");
    Console.ReadLine();
}

static void MassovyImport(NpgsqlConnection conn)
{
    Console.Clear();
    Console.WriteLine("--- МАССОВЫЙ ИМПОРТ ---");
    Console.WriteLine("Формат строки: Название RU | Название EN | Сезоны | Серии");
    Console.WriteLine("Пример: Ван-Пис | One Piece | 20 | 1100");
    Console.WriteLine("Когда закончите вставлять список, введите с новой строки слово END и нажмите Enter.\n");

    int added = 0;
    int skipped = 0;

    while (true)
    {
        string? line = Console.ReadLine()?.Trim();
        if (string.IsNullOrWhiteSpace(line)) continue;
        if (line.ToUpper() == "END") break;

        string[] parts = line.Split('|');
        if (parts.Length < 4)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"[Пропущено] Неверный формат: {line}");
            Console.ResetColor();
            continue;
        }

        string titleRu = parts[0].Trim();
        string titleEn = parts[1].Trim();

        int.TryParse(parts[2].Trim(), out int seasons);
        int.TryParse(parts[3].Trim(), out int episodes);
        if (seasons == 0) seasons = 1;

        string checkSql = "SELECT id FROM anime WHERE title_ru ILIKE @ru OR title_en ILIKE @en";
        using var checkCmd = new NpgsqlCommand(checkSql, conn);
        checkCmd.Parameters.AddWithValue("ru", titleRu);
        checkCmd.Parameters.AddWithValue("en", titleEn);

        if (checkCmd.ExecuteScalar() != null)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[Уже есть] {titleRu}");
            Console.ResetColor();
            skipped++;
            continue;
        }

        string insertSql = "INSERT INTO anime (title_ru, title_en, total_seasons, total_episodes) VALUES (@ru, @en, @s, @e)";
        using var insertCmd = new NpgsqlCommand(insertSql, conn);
        insertCmd.Parameters.AddWithValue("ru", titleRu);
        insertCmd.Parameters.AddWithValue("en", titleEn);
        insertCmd.Parameters.AddWithValue("s", seasons);
        insertCmd.Parameters.AddWithValue("e", episodes);
        insertCmd.ExecuteNonQuery();

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[Добавлено] {titleRu}");
        Console.ResetColor();
        added++;
    }

    Console.WriteLine($"\nИмпорт завершен! Добавлено: {added}, Пропущено (дубликаты/ошибки): {skipped}.");
    Console.WriteLine("Нажмите Enter...");
    Console.ReadLine();
}