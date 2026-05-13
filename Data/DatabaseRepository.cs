using Microsoft.Data.Sqlite;
using SwiftParser.Api.Models;

namespace SwiftParser.Api.Data;

public class DatabaseRepository
{
    private string _connectionString;
    private ILogger<DatabaseRepository> _logger;

    public DatabaseRepository(IConfiguration configuration, ILogger<DatabaseRepository> logger)
    {
        _connectionString = configuration.GetConnectionString("Swift") ?? "";
        if (string.IsNullOrEmpty(_connectionString))
        {
            _connectionString = "Data Source=swift_messages.db";
        }

        _logger = logger;
    }

    public async Task InitializeAsync()
    {
        try
        {
            await using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText =
                "CREATE TABLE IF NOT EXISTS SwiftMessages (" +
                "Id INTEGER PRIMARY KEY AUTOINCREMENT, " +
                "Sender TEXT, " +
                "Receiver TEXT, " +
                "Reference TEXT, " +
                "ValueDate TEXT, " +
                "Currency TEXT, " +
                "Amount REAL, " +
                "BankOperationCode TEXT, " +
                "OrderingCustomer TEXT, " +
                "Beneficiary TEXT, " +
                "RemittanceInfo TEXT, " +
                "Block1Raw TEXT, " +
                "Block2Raw TEXT, " +
                "Block4Raw TEXT, " +
                "CreatedAtUtc TEXT NOT NULL" +
                ");";
            await command.ExecuteNonQueryAsync();
            _logger.LogInformation("Database ok");
        }
        catch (Exception)
        {
            _logger.LogInformation("Database init failed");
            throw;
        }
    }

    public async Task<long> InsertAsync(SwiftMessageRecord record)
    {
        try
        {
            await using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText =
                "INSERT INTO SwiftMessages (" +
                "Sender, Receiver, Reference, ValueDate, Currency, Amount, BankOperationCode, " +
                "OrderingCustomer, Beneficiary, RemittanceInfo, " +
                "Block1Raw, Block2Raw, Block4Raw, CreatedAtUtc" +
                ") VALUES (" +
                "@Sender, @Receiver, @Reference, @ValueDate, @Currency, @Amount, @BankOperationCode, " +
                "@OrderingCustomer, @Beneficiary, @RemittanceInfo, " +
                "@Block1Raw, @Block2Raw, @Block4Raw, @CreatedAtUtc" +
                ");";
            command.Parameters.AddWithValue("@Sender", (object?)record.Sender ?? DBNull.Value);
            command.Parameters.AddWithValue("@Receiver", (object?)record.Receiver ?? DBNull.Value);
            command.Parameters.AddWithValue("@Reference", (object?)record.Reference ?? DBNull.Value);
            command.Parameters.AddWithValue("@ValueDate", (object?)record.ValueDate ?? DBNull.Value);
            command.Parameters.AddWithValue("@Currency", (object?)record.Currency ?? DBNull.Value);
            command.Parameters.AddWithValue("@Amount", record.Amount.HasValue ? (double)record.Amount.Value : DBNull.Value);
            command.Parameters.AddWithValue("@BankOperationCode", (object?)record.BankOperationCode ?? DBNull.Value);
            command.Parameters.AddWithValue("@OrderingCustomer", (object?)record.OrderingCustomer ?? DBNull.Value);
            command.Parameters.AddWithValue("@Beneficiary", (object?)record.Beneficiary ?? DBNull.Value);
            command.Parameters.AddWithValue("@RemittanceInfo", (object?)record.RemittanceInfo ?? DBNull.Value);
            command.Parameters.AddWithValue("@Block1Raw", (object?)record.Block1Raw ?? DBNull.Value);
            command.Parameters.AddWithValue("@Block2Raw", (object?)record.Block2Raw ?? DBNull.Value);
            command.Parameters.AddWithValue("@Block4Raw", (object?)record.Block4Raw ?? DBNull.Value);
            command.Parameters.AddWithValue("@CreatedAtUtc", record.CreatedAtUtc.ToString("o"));
            await command.ExecuteNonQueryAsync();

            await using var idCommand = connection.CreateCommand();
            idCommand.CommandText = "SELECT last_insert_rowid();";
            var scalar = await idCommand.ExecuteScalarAsync();
            var id = Convert.ToInt64(scalar);
            _logger.LogInformation("Row saved");
            return id;
        }
        catch (Exception)
        {
            _logger.LogInformation("Insert failed");
            throw;
        }
    }
}
