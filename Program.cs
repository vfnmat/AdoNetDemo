using System.Text.Json;
using Npgsql;

string connString = LoadConnectionString();

using var conn = new NpgsqlConnection(connString);
conn.Open();

// Базовая v1.0: пересоздание таблицы при старте (в v2 заменим на безопасное сохранение)
Vipolnit(conn, """
    DROP TABLE IF EXISTS anime CASCADE;
    CREATE TABLE anime (
        id SERIAL PRIMARY KEY,
        title_ru TEXT NOT NULL,
        title_en TEXT NOT NULL,
        total_seasons INT DEFAULT 1,
        total_episodes INT DEFAULT 0,
        rating INT DEFAULT NULL,
        status TEXT DEFAULT 'unwatched',
        current_season INT DEFAULT 0,
        current_episode INT DEFAULT 0
    );
""");

while (true)
{
    Console.Clear();
    Console.WriteLine("\u001b[32m=====================================\u001b[0m");
    Console.WriteLine("\u001b[32m       МОЙ АНИМЕ-ТРЕКЕР v1.0         \u001b[0m");
    Console.WriteLine("\u001b[32m=====================================\u001b[0m");
    Console.WriteLine("1. Показать всё аниме");
    Console.WriteLine("2. Показать те, что смотрю сейчас");
    Console.WriteLine("3. Показать просмотренные");
    Console.WriteLine("4. Показать непросмотренные");
    Console.WriteLine("5. Изменить статус / прогресс аниме");
    Console.WriteLine("0. Выход");
    Console.WriteLine("\u001b[32m=====================================\u001b[0m");
    Console.Write("Выберите действие: ");

    string? choice = Console.ReadLine();
    switch (choice)
    {
        case "1":
            // Намеренный баг v1.0 из истории: вместо "all" передавали "unwatched" (поправим в v2)
            PokazatAnime(conn, "unwatched");
            break;
        case "2":
            PokazatAnime(conn, "watching");
            break;
        case "3":
            PokazatAnime(conn, "watched");
            break;
        case "4":
            PokazatAnime(conn, "unwatched");
            break;
        case "5":
            IzmenitStatus(conn);
            break;
        case "0":
            return;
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

static void PokazatAnime(NpgsqlConnection conn, string filterStatus)
{
    Console.Clear();

    string sql = filterStatus == "all"
        ? "SELECT id, title_ru, total_episodes, current_episode, rating, status FROM anime ORDER BY title_ru ASC"
        : "SELECT id, title_ru, total_episodes, current_episode, rating, status FROM anime WHERE status = @status ORDER BY title_ru ASC";

    using var cmd = new NpgsqlCommand(sql, conn);
    if (filterStatus != "all") cmd.Parameters.AddWithValue("status", filterStatus);

    using var reader = cmd.ExecuteReader();

    Console.WriteLine("\u001b[32mID | Название | Прогресс | Оценка | Статус\u001b[0m");
    Console.WriteLine("----------------------------------------------------------------------");

    bool hasData = false;
    while (reader.Read())
    {
        hasData = true;
        int id = reader.GetInt32(0);
        string title = reader.GetString(1);
        int totalEp = reader.GetInt32(2);
        int currentEp = reader.GetInt32(3);
        int rating = reader.IsDBNull(4) ? 0 : reader.GetInt32(4);
        string status = reader.GetString(5);

        string totalStr = totalEp == 0 ? "?" : totalEp.ToString();
        string ratingStr = rating == 0 ? "-" : rating.ToString();
        string statusRu = status switch
        {
            "watching" => "Смотрю",
            "watched" => "Просмотрено",
            _ => "Не начато"
        };

        Console.WriteLine($"{id,-3} | {title,-40} | {currentEp} из {totalStr,-5} | {ratingStr,-5} | {statusRu}");
    }

    if (!hasData) Console.WriteLine("Список пуст.");

    Console.WriteLine("\nНажмите Enter, чтобы вернуться в меню...");
    Console.ReadLine();
}

static void IzmenitStatus(NpgsqlConnection conn)
{
    Console.Clear();
    Console.Write("Введите ID аниме (или Enter для отмены): ");
    string? idInput = Console.ReadLine();

    if (string.IsNullOrWhiteSpace(idInput) || !int.TryParse(idInput, out int id)) return;

    Console.WriteLine("Что изменить?");
    Console.WriteLine("1. Изменить серию (сейчас смотрю)");
    Console.WriteLine("2. Изменить сезон (сейчас смотрю)");
    Console.WriteLine("3. Завершить просмотр (поставить оценку)");
    Console.Write("Ваш выбор: ");
    string? action = Console.ReadLine();

    if (action == "1")
    {
        Console.Write("Введите новую серию: ");
        if (int.TryParse(Console.ReadLine(), out int ep))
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
        Console.Write("Введите новый сезон: ");
        if (int.TryParse(Console.ReadLine(), out int season))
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
        Console.Write("Оцените аниме от 1 до 10: ");
        if (int.TryParse(Console.ReadLine(), out int rate) && rate >= 1 && rate <= 10)
        {
            using var cmd = new NpgsqlCommand("""
                UPDATE anime
                SET status = 'watched', rating = @rate,
                    current_episode = CASE WHEN total_episodes > 0 THEN total_episodes ELSE current_episode END
                WHERE id = @id
            """, conn);
            cmd.Parameters.AddWithValue("rate", rate);
            cmd.Parameters.AddWithValue("id", id);
            cmd.ExecuteNonQuery();
            Console.WriteLine("Поздравляю с просмотром! Оценка сохранена.");
        }
        else
        {
            Console.WriteLine("Оценка должна быть от 1 до 10.");
        }
    }

    Console.WriteLine("Нажмите Enter...");
    Console.ReadLine();
}