using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Threading;

namespace Interstellar.MigrationTool.Services.Conformity
{
    /// <summary>Resultado da remoção dos objectos de uma base de dados (para o registo RF-17).</summary>
    public class RemovalEntry
    {
        public string ObjectType { get; set; }
        public string Name { get; set; }
        public string Reason { get; set; }
        public bool Removed { get; set; }
        public string Error { get; set; }
    }

    /// <summary>Operações sobre a cópia de trabalho: restaurar a partir de um backup, remover objectos, eliminar.</summary>
    public static class ConformityEngine
    {
        /// <summary>Nome único para a cópia de trabalho temporária.</summary>
        public static string WorkDatabaseName(string companyCode) =>
            "INTERSTELLAR_WRK_" + new string((companyCode ?? "X").Where(char.IsLetterOrDigit).ToArray()) + "_" + DateTime.Now.ToString("yyyyMMddHHmmss");

        /// <summary>Restaura o backup como base de dados nova (a original nunca é tocada).</summary>
        public static void RestoreWorkCopy(string masterConnection, string backupFile, string workDatabase, CancellationToken ct)
        {
            using (var cn = new SqlConnection(masterConnection))
            {
                cn.Open();

                string dataPath, logPath;
                using (var cmd = cn.CreateCommand())
                {
                    cmd.CommandText = "select cast(serverproperty('InstanceDefaultDataPath') as nvarchar(260)), cast(serverproperty('InstanceDefaultLogPath') as nvarchar(260))";
                    using (var r = cmd.ExecuteReader())
                    {
                        r.Read();
                        dataPath = r.IsDBNull(0) ? null : r.GetString(0);
                        logPath = r.IsDBNull(1) ? dataPath : r.GetString(1);
                    }
                }
                if (string.IsNullOrEmpty(dataPath)) throw new InvalidOperationException("Não foi possível obter a pasta de dados do SQL Server para a cópia de trabalho.");

                var moves = new List<string>();
                using (var cmd = cn.CreateCommand())
                {
                    cmd.CommandTimeout = 0;
                    cmd.CommandText = "restore filelistonly from disk = @file";
                    cmd.Parameters.AddWithValue("@file", backupFile);
                    using (var r = cmd.ExecuteReader())
                    {
                        int i = 0;
                        while (r.Read())
                        {
                            var logical = Convert.ToString(r["LogicalName"]);
                            bool isLog = string.Equals(Convert.ToString(r["Type"]), "L", StringComparison.OrdinalIgnoreCase);
                            var ext = isLog ? ".ldf" : (i == 0 ? ".mdf" : ".ndf");
                            var target = Path.Combine(isLog ? logPath : dataPath, $"{workDatabase}_{i++}{ext}");
                            moves.Add($"move N'{logical.Replace("'", "''")}' to N'{target.Replace("'", "''")}'");
                        }
                    }
                }

                using (var cmd = cn.CreateCommand())
                {
                    cmd.CommandTimeout = 0;
                    cmd.CommandText = $"restore database [{workDatabase}] from disk = @file with {string.Join(", ", moves)}, recovery";
                    cmd.Parameters.AddWithValue("@file", backupFile);
                    using (ct.Register(() => { try { cmd.Cancel(); } catch (Exception) { } }))
                    {
                        try { cmd.ExecuteNonQuery(); }
                        catch (SqlException) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
                    }
                }

                using (var cmd = cn.CreateCommand())
                {
                    cmd.CommandText = $"alter database [{workDatabase}] set recovery simple";
                    try { cmd.ExecuteNonQuery(); } catch (SqlException) { /* não crítico */ }
                }
            }
        }

        /// <summary>Elimina a cópia de trabalho (ignora erros: é limpeza).</summary>
        public static void DropWorkCopy(string masterConnection, string workDatabase)
        {
            try
            {
                using (var cn = new SqlConnection(masterConnection))
                {
                    cn.Open();
                    using (var cmd = cn.CreateCommand())
                    {
                        cmd.CommandTimeout = 120;
                        cmd.CommandText =
                            $"if db_id(N'{workDatabase}') is not null begin alter database [{workDatabase}] set single_user with rollback immediate; drop database [{workDatabase}]; end";
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception)
            {
                // a limpeza não deve esconder o erro original
            }
        }

        /// <summary>
        /// Remove os objectos da cópia de trabalho, por ordem (triggers, views, funções, procedures, tabelas).
        /// Pára no primeiro erro (RF-18) e devolve o registo do que foi feito.
        /// </summary>
        public static void Remove(string workConnection, IEnumerable<LocalObject> objects, List<RemovalEntry> entries, Action<string> log, CancellationToken ct)
        {
            var ordered = objects.OrderBy(o => o.RemovalOrder).ThenBy(o => o.Name, StringComparer.OrdinalIgnoreCase).ToList();
            // RF-18: nada é removido se algum objecto aprovado ainda for referenciado por objectos que ficam
            var unresolved = ConformityScanner.FindDependents(workConnection, ordered);
            if (unresolved.Count > 0)
            {
                foreach (var o in ordered.Where(o => unresolved.ContainsKey($"{o.Schema}.{o.Name}")))
                {
                    var who = string.Join(", ", unresolved[$"{o.Schema}.{o.Name}"].Take(5));
                    entries.Add(new RemovalEntry { ObjectType = o.ObjectType, Name = $"{o.Schema}.{o.Name}", Reason = o.Reason, Removed = false, Error = "Dependências não resolvidas: " + who });
                    log?.Invoke($"[ERRO] {o.TypeLabel} {o.Schema}.{o.Name} é referenciado por objectos que ficam ({who}) — dependências não resolvidas");
                }
                throw new InvalidOperationException($"{unresolved.Count} objecto(s) com dependências não resolvidas; não foi removido nada.");
            }
            var tables = ordered.Where(o => o.ObjectType == "TABLE").ToList();

            using (var cn = new SqlConnection(workConnection))
            {
                cn.Open();

                foreach (var o in ordered)
                {
                    ct.ThrowIfCancellationRequested();

                    // antes de eliminar uma tabela, soltam-se as chaves estrangeiras entre tabelas que também vão ser removidas
                    if (o.ObjectType == "TABLE") DropForeignKeysBetween(cn, tables);

                    var entry = new RemovalEntry { ObjectType = o.ObjectType, Name = $"{o.Schema}.{o.Name}", Reason = o.Reason };
                    entries.Add(entry);
                    try
                    {
                        using (var cmd = cn.CreateCommand())
                        {
                            cmd.CommandTimeout = 300;
                            cmd.CommandText = DropStatement(o);
                            cmd.ExecuteNonQuery();
                        }
                        entry.Removed = true;
                        log?.Invoke($"[OK] Removido {o.TypeLabel} {entry.Name} — {o.Reason}");
                    }
                    catch (SqlException ex)
                    {
                        entry.Error = ex.Message;
                        log?.Invoke($"[ERRO] Não foi possível remover {o.TypeLabel} {entry.Name}: {ex.Message}");
                        throw new InvalidOperationException($"Falha ao remover {o.TypeLabel} {entry.Name}: {ex.Message}");
                    }
                }
            }
        }

        private static string DropStatement(LocalObject o)
        {
            string Q(string s) => "[" + (s ?? string.Empty).Replace("]", "]]") + "]";
            var full = $"{Q(o.Schema)}.{Q(o.Name)}";
            switch (o.ObjectType)
            {
                case "TABLE": return $"drop table {full}";
                case "VIEW": return $"drop view {full}";
                case "PROCEDURE": return $"drop procedure {full}";
                case "FUNCTION": return $"drop function {full}";
                case "TRIGGER": return $"drop trigger {full}";
                default: throw new InvalidOperationException("Tipo de objecto desconhecido: " + o.ObjectType);
            }
        }

        private static void DropForeignKeysBetween(SqlConnection cn, List<LocalObject> tables)
        {
            var names = new HashSet<string>(tables.Select(t => $"{t.Schema}.{t.Name}"), StringComparer.OrdinalIgnoreCase);
            var statements = new List<string>();
            using (var cmd = cn.CreateCommand())
            {
                cmd.CommandText =
                    "select fk.name, ps.name as psch, pt.name as pname, rs.name as rsch, rt.name as rname from sys.foreign_keys fk " +
                    "join sys.objects pt on pt.object_id = fk.parent_object_id join sys.schemas ps on ps.schema_id = pt.schema_id " +
                    "join sys.objects rt on rt.object_id = fk.referenced_object_id join sys.schemas rs on rs.schema_id = rt.schema_id";
                using (var r = cmd.ExecuteReader())
                    while (r.Read())
                    {
                        var parent = $"{r["psch"]}.{r["pname"]}";
                        var referenced = $"{r["rsch"]}.{r["rname"]}";
                        if (names.Contains(parent) && names.Contains(referenced))
                            statements.Add($"alter table [{r["psch"]}].[{r["pname"]}] drop constraint [{r["name"]}]");
                    }
            }
            foreach (var s in statements)
                using (var cmd = cn.CreateCommand()) { cmd.CommandText = s; cmd.ExecuteNonQuery(); }
        }
    }
}
