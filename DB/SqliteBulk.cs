using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using System.Linq.Expressions;

namespace portaBLe.DB;

// Writes many rows at once: one prepared statement per row inside a single transaction, without Entity Framework's change
// tracking. 4.4 million score updates take well under a minute.
public static class SqliteBulk
{
    // Updates those columns of existing rows, found by their key: BulkUpdateAsync(maps, m => new { m.Stars, m.Worth }). The
    // entities only need their key and those columns.
    public static Task BulkUpdateAsync<T>(this DbContext dbContext, IReadOnlyCollection<T> entities, Expression<Func<T, object?>> columns) where T : class
    {
        var type = dbContext.Model.FindEntityType(typeof(T)) ?? throw new ArgumentException($"{typeof(T).Name} isn't in the database");
        var updated = MemberNames(columns).Select(name => type.FindProperty(name) ?? throw new ArgumentException($"{typeof(T).Name}.{name} isn't a column")).ToList();
        var key = type.FindPrimaryKey()!.Properties;
        var parameters = updated.Concat(key).ToList();
        var sql = $"UPDATE \"{type.GetTableName()}\" SET {string.Join(", ", updated.Select((p, i) => $"{Column(p)} = $p{i}"))} "
            + $"WHERE {string.Join(" AND ", key.Select((p, i) => $"{Column(p)} = $p{updated.Count + i}"))}";
        return Execute(dbContext, sql, entities, parameters.Select(p => ValueOf<T>(p)).ToList());
    }

    // Inserts rows. foreignKeys: columns without a property in the model (by name), e.g. "ModifiersRatingId".
    public static Task BulkInsertAsync<T>(this DbContext dbContext, IReadOnlyCollection<T> entities, params (string Column, Func<T, object?> Value)[] foreignKeys) where T : class
    {
        var type = dbContext.Model.FindEntityType(typeof(T)) ?? throw new ArgumentException($"{typeof(T).Name} isn't in the database");
        var properties = type.GetProperties().Where(p => p.PropertyInfo != null).ToList();
        var names = properties.Select(Column).Concat(foreignKeys.Select(f => $"\"{f.Column}\"")).ToList();
        var sql = $"INSERT INTO \"{type.GetTableName()}\" ({string.Join(", ", names)}) VALUES ({string.Join(", ", names.Select((_, i) => $"$p{i}"))})";
        return Execute(dbContext, sql, entities, properties.Select(p => ValueOf<T>(p)).Concat(foreignKeys.Select(f => f.Value)).ToList());
    }

    private static async Task Execute<T>(DbContext dbContext, string sql, IEnumerable<T> entities, List<Func<T, object?>> values)
    {
        await dbContext.Database.OpenConnectionAsync();
        try
        {
            var connection = (SqliteConnection)dbContext.Database.GetDbConnection();
            using var transaction = connection.BeginTransaction();
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            var parameters = values.Select((_, i) => command.Parameters.AddWithValue($"$p{i}", DBNull.Value)).ToList();
            foreach (var entity in entities)
            {
                for (int i = 0; i < values.Count; i++) parameters[i].Value = values[i](entity) ?? DBNull.Value;
                command.ExecuteNonQuery();
            }
            transaction.Commit();
        }
        finally
        {
            await dbContext.Database.CloseConnectionAsync();
        }
    }

    private static string Column(IProperty property) => $"\"{property.GetColumnName()}\"";

    // Reads a property of an entity as it's stored (through its value converter)
    private static Func<T, object?> ValueOf<T>(IProperty property)
    {
        var entity = Expression.Parameter(typeof(T));
        var read = Expression.Lambda<Func<T, object?>>(
            Expression.Convert(Expression.Property(entity, property.PropertyInfo!), typeof(object)), entity).Compile();
        var converter = property.GetValueConverter();
        return converter == null ? read : e => converter.ConvertToProvider(read(e));
    }

    private static IEnumerable<string> MemberNames<T>(Expression<Func<T, object?>> columns) => columns.Body switch
    {
        NewExpression e => e.Arguments.Select(a => ((MemberExpression)a).Member.Name),
        UnaryExpression { Operand: MemberExpression member } => new[] { member.Member.Name },
        MemberExpression member => new[] { member.Member.Name },
        _ => throw new ArgumentException("Columns: x => new { x.A, x.B } or x => x.A"),
    };
}
