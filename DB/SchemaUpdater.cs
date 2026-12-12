using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using System.Data.Common;

namespace portaBLe.DB;

// Adds the tables and columns of the models a database lacks (built before they existed), empty. A new property in a model
// needs nothing else: no migration, and no check where it's used.
public static class SchemaUpdater
{
    public static async Task UpdateAsync(string name, string path)
    {
        using var dbContext = Databases.Create($"Data Source={path};");
        var connection = dbContext.Database.GetDbConnection();
        await connection.OpenAsync();

        foreach (var entityType in dbContext.Model.GetEntityTypes())
        {
            var tableName = entityType.GetTableName();
            if (tableName == null) continue;

            var existing = await ColumnsOf(connection, tableName);
            if (existing.Count == 0)
            {
                await CreateTable(dbContext, tableName);
                Console.WriteLine($"[{name}] Created missing table {tableName}");
                continue;
            }

            var table = StoreObjectIdentifier.Table(tableName, entityType.GetSchema());
            foreach (var property in entityType.GetProperties())
            {
                var column = property.GetColumnName(table);
                if (column == null || existing.Contains(column)) continue;
                await dbContext.Database.ExecuteSqlRawAsync(
                    $"ALTER TABLE \"{tableName}\" ADD COLUMN \"{column}\" {property.GetColumnType(table)} {Constraint(property)}");
                Console.WriteLine($"[{name}] Added missing column {tableName}.{column}");
            }
        }
    }

    private static async Task<HashSet<string>> ColumnsOf(DbConnection connection, string tableName)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info(\"{tableName}\")";
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) columns.Add(reader.GetString(1));
        return columns;
    }

    private static async Task CreateTable(AppContext dbContext, string tableName)
    {
        var sql = dbContext.Database.GenerateCreateScript()
            .Split(";", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .First(s => s.StartsWith($"CREATE TABLE \"{tableName}\""));
        await dbContext.Database.ExecuteSqlRawAsync(sql);
    }

    private static string Constraint(IProperty property)
    {
        if (property.IsNullable) return "NULL";
        // Columns stored through a converter (the curves: points as text) default to their stored type's empty value
        var storedType = property.GetValueConverter()?.ProviderClrType ?? property.ClrType;
        return $"NOT NULL DEFAULT {(storedType == typeof(string) ? "''" : "0")}";
    }
}
