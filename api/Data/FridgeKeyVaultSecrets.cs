using System.Data.Common;

namespace FridgeApi.Data;

public static class FridgeKeyVaultSecrets
{
    // The secret is stored in ODBC format (shared with other tools). The .NET SQL Server client
    // understands the rest (Server, Database, Uid, Pwd, Encrypt) but not "Driver", so drop it
    // and rewrite the rest in the format the .NET client expects.
    public static string ToSqlClientConnectionString(string odbcConnectionString)
    {
        // Parse with ODBC rules so values wrapped in {braces} are read correctly.
        var odbc = new DbConnectionStringBuilder(useOdbcRules: true) { ConnectionString = odbcConnectionString };
        odbc.Remove("Driver");
        var sql = new DbConnectionStringBuilder();
        foreach (string key in odbc.Keys)
            sql[key] = Unbrace((string)odbc[key]);
        return sql.ConnectionString;
    }

    // ODBC wraps values in braces, e.g. Pwd={secret}; "}}" inside stands for a single "}".
    private static string Unbrace(string value) =>
        value.Length >= 2 && value.StartsWith('{') && value.EndsWith('}')
            ? value[1..^1].Replace("}}", "}")
            : value;
}
