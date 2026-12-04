using System.Reflection;
using Npgsql;

namespace ResilientOrders.Infrastructure.Persistence;

/// <summary>
///     Aplica os scripts de <c>Persistence/Scripts</c> que o banco ainda não
///     recebeu, em ordem de nome, e anota cada um numa tabela de histórico. Faz
///     o papel das migrations do EF Core.
/// </summary>
/// <remarks>
///     <para>
///         Os scripts são recursos embutidos no assembly, então a API e os
///         testes aplicam exatamente os mesmos arquivos. Um script aplicado
///         nunca é editado: uma mudança no schema é um script novo, com o
///         próximo número (<c>0002_...sql</c>).
///     </para>
///     <para>
///         Roda na inicialização da API. Com várias réplicas subindo juntas
///         (passo 14), duas poderiam tentar aplicar o mesmo script; isso será
///         tratado lá.
///     </para>
/// </remarks>
internal sealed class SchemaMigrator(NpgsqlDataSource dataSource)
{
    // O prefixo dos nomes dos recursos embutidos: o namespace raiz mais a pasta
    // dos scripts.
    private const string ScriptResourcePrefix =
        "ResilientOrders.Infrastructure.Persistence.Scripts.";

    // Fica fora do schema de pedidos, porque não é dado de negócio.
    // IF NOT EXISTS existe nos dois comandos do PostgreSQL. No SQL Server,
    // CREATE SCHEMA e CREATE TABLE não têm essa opção: seria preciso checar
    // sys.schemas e sys.tables antes.
    private const string CreateHistorySql =
        """
        CREATE SCHEMA IF NOT EXISTS migrations;

        CREATE TABLE IF NOT EXISTS migrations.applied_scripts (
            name text PRIMARY KEY,
            applied_at timestamptz NOT NULL DEFAULT now()
        );
        """;

    private const string SelectAppliedSql =
        "SELECT name FROM migrations.applied_scripts";

    // O applied_at vem do DEFAULT now(), o instante do início da transação.
    // No SQL Server, o DEFAULT seria SYSUTCDATETIME().
    private const string InsertAppliedSql =
        "INSERT INTO migrations.applied_scripts (name) VALUES ($1)";

    /// <summary>
    ///     Aplica os scripts pendentes. Rodar de novo com o banco em dia não
    ///     faz nada.
    /// </summary>
    /// <param name="cancellationToken">
    ///     Cancela entre um script e outro, ou no meio de um (que então é
    ///     desfeito).
    /// </param>
    /// <returns>Os nomes dos scripts aplicados agora, em ordem.</returns>
    public async Task<IReadOnlyList<string>> MigrateAsync(
        CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection =
            await dataSource.OpenConnectionAsync(cancellationToken);

        await ExecuteAsync(
            connection,
            CreateHistorySql,
            transaction: null,
            cancellationToken);

        HashSet<string> applied =
            await ReadAppliedAsync(connection, cancellationToken);

        List<string> pending =
            [.. ScriptNames().Where(name => !applied.Contains(name))];

        foreach (string scriptName in pending)
        {
            string script = ReadScript(scriptName);

            // Um script e a sua linha no histórico na mesma transação: ou os
            // dois ficam, ou nenhum. O PostgreSQL desfaz até CREATE TABLE e
            // CREATE SCHEMA num ROLLBACK, então um script que falha no meio não
            // deixa metade das tabelas criadas. O arquivo inteiro vai num
            // comando só. No SQL Server isso não funcionaria com qualquer
            // script: CREATE SCHEMA precisa ser o único comando do lote, e o
            // "GO" que separa os lotes no SSMS não é T-SQL, então o script
            // teria que ser dividido antes de enviar.
            await using NpgsqlTransaction transaction =
                await connection.BeginTransactionAsync(cancellationToken);

            await ExecuteAsync(
                connection,
                script,
                transaction,
                cancellationToken);
            await RecordAppliedAsync(
                connection,
                scriptName,
                transaction,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        return pending;
    }

    /// <summary>
    ///     Os scripts embutidos, pelo nome do arquivo, em ordem (o prefixo
    ///     numérico decide).
    /// </summary>
    internal static List<string> ScriptNames()
    {
        Assembly assembly = typeof(SchemaMigrator).Assembly;

        List<string> names =
        [
            .. assembly.GetManifestResourceNames()
                .Where(IsScript)
                .Select(resource => resource[ScriptResourcePrefix.Length..])
                .Order(StringComparer.Ordinal)
        ];

        return names;

        static bool IsScript(string resource) =>
            resource.StartsWith(ScriptResourcePrefix, StringComparison.Ordinal);
    }

    private static string ReadScript(string scriptName)
    {
        Assembly assembly = typeof(SchemaMigrator).Assembly;
        string resourceName = ScriptResourcePrefix + scriptName;

        using Stream stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"Script '{resourceName}' não encontrado.");
        using StreamReader reader = new(stream);

        return reader.ReadToEnd();
    }

    private static async Task<HashSet<string>> ReadAppliedAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken)
    {
        await using NpgsqlCommand command = new(SelectAppliedSql, connection);
        await using NpgsqlDataReader reader =
            await command.ExecuteReaderAsync(cancellationToken);

        HashSet<string> applied = new(StringComparer.Ordinal);

        while (await reader.ReadAsync(cancellationToken))
        {
            applied.Add(reader.GetString(0));
        }

        return applied;
    }

    private static async Task RecordAppliedAsync(
        NpgsqlConnection connection,
        string scriptName,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using NpgsqlCommand command =
            new(InsertAppliedSql, connection, transaction);
        command.Parameters.Add(
            new NpgsqlParameter<string> { TypedValue = scriptName });

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        string sql,
        NpgsqlTransaction? transaction,
        CancellationToken cancellationToken)
    {
        await using NpgsqlCommand command = new(sql, connection, transaction);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
