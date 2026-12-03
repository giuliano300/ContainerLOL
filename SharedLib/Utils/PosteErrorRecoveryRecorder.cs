using System.Data;
using Microsoft.EntityFrameworkCore;

namespace SharedLib.Utils;

/// <summary>
/// Writes Poste errors to the central catalogue without coupling every automation
/// to the backoffice recovery entity model. Recovery itself is dispatched centrally.
/// </summary>
public static class PosteErrorRecoveryRecorder
{
    public static async Task RecordAsync(
        DbContext db,
        int recipientId,
        string product,
        string function,
        string? errorMessage,
        string? errorCode,
        CancellationToken cancellationToken)
    {
        if (recipientId <= 0 || string.IsNullOrWhiteSpace(product) || string.IsNullOrWhiteSpace(function)) return;
        var connection = db.Database.GetDbConnection();
        var close = connection.State != ConnectionState.Open;
        try
        {
            if (close) await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "dbo.RegisterPosteErrorOccurrence";
            command.CommandType = CommandType.StoredProcedure;
            Add(command, "@RecipientId", DbType.Int32, recipientId);
            Add(command, "@Product", DbType.String, product.Trim().ToUpperInvariant());
            Add(command, "@Function", DbType.String, NormalizeFunction(function));
            Add(command, "@ErrorCode", DbType.String, string.IsNullOrWhiteSpace(errorCode) ? DBNull.Value : errorCode.Trim());
            Add(command, "@ErrorMessage", DbType.String, errorMessage ?? string.Empty);
            Add(command, "@ContextJson", DbType.String, DBNull.Value);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Error capture must never replace the original workflow outcome.
            // The deployment script may legitimately not be installed during a rolling release.
        }
        finally
        {
            if (close && connection.State == ConnectionState.Open) await connection.CloseAsync();
        }
    }

    private static void Add(System.Data.Common.DbCommand command, string name, DbType type, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name; parameter.DbType = type; parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static string NormalizeFunction(string value)
    {
        var compact = value.Trim().ToLowerInvariant().Replace("_", string.Empty).Replace("-", string.Empty).Replace(" ", string.Empty);
        return compact switch
        {
            "recuperastato" => "recupera-stato",
            "recuperaservizio" => "recupera-servizio",
            "recuperadocumentofinale" => "recupera-documento-finale",
            _ => compact
        };
    }
}
