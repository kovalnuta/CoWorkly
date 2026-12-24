using System.Data.Common;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoWorkly.Data;

internal static class DatabaseErrors
{
    // Use only around database calls. Keep provider diagnostics out of the UI.
    public static bool Handles(Exception ex) =>
        ex is DbException or DbUpdateException or TimeoutException or IOException
            or SocketException or InvalidOperationException or OperationCanceledException
            or ArgumentException or FormatException or InvalidCastException
        || ex.InnerException is { } cause && Handles(cause);

    public static string Describe(Exception error, bool writing = false, bool migration = false)
    {
        var pg = error.GetBaseException() as PostgresException;
        Trace.TraceWarning("Database: {0}, SQLSTATE {1}", error.GetBaseException().GetType().Name, pg?.SqlState);
        return pg?.SqlState switch
        {
            "23P01" when migration => "В базе есть пересекающиеся брони одного места. Сохраните резервную копию и проверьте интервалы в Bookings. Записи не удалялись.",
            "23514" or "22000" when migration => "Проверьте даты в Bookings. Начало каждой брони должно быть раньше окончания. Записи не удалялись.",
            "23P01" => "Место уже занято на часть выбранного времени. Выберите другой период или место.",
            "23514" => "Начало бронирования должно быть раньше окончания.",
            "0A000" when migration => "Проверьте, что на сервере PostgreSQL доступно расширение btree_gist.",
            "23505" => "Такая запись уже существует. Проверьте введённые данные.",
            "23503" => "Данные изменились. Откройте комнату заново или войдите повторно.",
            "42501" when migration => "Недостаточно прав для миграции. Попросите администратора установить btree_gist и проверить права на таблицу Bookings.",
            "42501" => "Недостаточно прав для операции с базой данных.",
            "28P01" or "28000" => "Проверьте пользователя и пароль подключения к PostgreSQL.",
            "40001" or "40P01" => "Операция отменена из-за параллельного изменения данных. Обновите места.",
            "42P01" or "42703" => "Структура базы устарела. Проверьте миграции и перезапустите приложение.",
            _ when writing => "Не удалось подтвердить результат записи. Проверьте соединение и обновите данные перед повтором.",
            _ when error.GetBaseException() is TimeoutException || pg?.SqlState == "57014" =>
                "База данных не ответила вовремя. Повторите попытку.",
            _ => "Не удалось получить данные. Проверьте подключение к PostgreSQL и повторите попытку."
        };
    }
}
