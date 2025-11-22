using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;

namespace PolicyCertificateImporter;

public partial class MainWindow : Window
{
    private CancellationTokenSource? _cts;
    private bool _isRunning;

    public MainWindow()
    {
        InitializeComponent();
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        using var dialog = new FolderBrowserDialog();
        dialog.ShowNewFolderButton = false;
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            RootFolderTextBox.Text = dialog.SelectedPath;
        }
    }

    private async void OnStart(object sender, RoutedEventArgs e)
    {
        if (_isRunning)
        {
            return;
        }

        var rootFolder = RootFolderTextBox.Text.Trim();
        var connectionString = ConnectionStringTextBox.Text.Trim();
        var tableName = TableNameTextBox.Text.Trim();

        if (!Directory.Exists(rootFolder))
        {
            AppendLog("La cartella specificata non esiste.");
            return;
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            AppendLog("Inserire una connection string valida.");
            return;
        }

        if (!IsValidTableName(tableName))
        {
            AppendLog("Specificare un nome tabella valido (solo lettere, numeri e underscore, senza spazi).");
            return;
        }

        _cts = new CancellationTokenSource();
        _isRunning = true;
        StartButton.IsEnabled = false;
        CancelButton.IsEnabled = true;
        LogTextBox.Clear();
        Progress.Value = 0;

        try
        {
            await ImportAsync(rootFolder, connectionString, tableName, _cts.Token);
        }
        catch (OperationCanceledException)
        {
            AppendLog("Import annullato dall'utente.");
        }
        catch (Exception ex)
        {
            AppendLog($"Errore: {ex.Message}");
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            _isRunning = false;
            StartButton.IsEnabled = true;
            CancelButton.IsEnabled = false;
            Progress.Value = 0;
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
    }

    private async Task ImportAsync(string rootFolder, string connectionString, string tableName, CancellationToken cancellationToken)
    {
        var files = new List<string>();
        foreach (var file in Directory.EnumerateFiles(rootFolder, "*.pdf", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            files.Add(file);
        }

        var totalFiles = files.Count;
        AppendLog($"Trovati {totalFiles} file PDF.");

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await CreateTableIfMissingAsync(connection, tableName, cancellationToken);

        var batch = CreateSchemaDataTable();
        var processed = 0;
        const int batchSize = 5000;

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var fileName = Path.GetFileName(file);
            var idString = Path.GetFileNameWithoutExtension(file);
            if (!int.TryParse(idString, out var idPolizza))
            {
                AppendLog($"Nome file non convertibile in int: {fileName}, salto.");
                continue;
            }

            var path = Path.GetDirectoryName(file) ?? string.Empty;

            var row = batch.NewRow();
            row["IDPolizza"] = idPolizza;
            row["FileName"] = fileName;
            row["Path"] = path;
            row["FullPath"] = file;
            batch.Rows.Add(row);

            if (batch.Rows.Count >= batchSize)
            {
                await WriteBatchAsync(connection, tableName, batch, cancellationToken);
                processed += batch.Rows.Count;
                batch.Clear();
                UpdateProgress(processed, totalFiles);
            }
        }

        if (batch.Rows.Count > 0)
        {
            await WriteBatchAsync(connection, tableName, batch, cancellationToken);
            processed += batch.Rows.Count;
            batch.Clear();
            UpdateProgress(processed, totalFiles);
        }

        AppendLog("Import completato.");
        UpdateProgress(totalFiles, totalFiles);
    }

    private static DataTable CreateSchemaDataTable()
    {
        var table = new DataTable();
        table.Columns.Add("IDPolizza", typeof(int));
        table.Columns.Add("FileName", typeof(string));
        table.Columns.Add("Path", typeof(string));
        table.Columns.Add("FullPath", typeof(string));
        return table;
    }

    private static async Task CreateTableIfMissingAsync(SqlConnection connection, string tableName, CancellationToken cancellationToken)
    {
        var sql = $@"IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = @table)
BEGIN
    CREATE TABLE [dbo].[{tableName}] (
        IDPolizza INT NOT NULL,
        FileName NVARCHAR(260) NOT NULL,
        [Path] NVARCHAR(4000) NOT NULL,
        FullPath NVARCHAR(4000) NOT NULL
    );
    CREATE INDEX IX_{tableName}_IDPolizza ON [dbo].[{tableName}] (IDPolizza);
END";

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@table", tableName);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task WriteBatchAsync(SqlConnection connection, string tableName, DataTable batch, CancellationToken cancellationToken)
    {
        using var bulkCopy = new SqlBulkCopy(connection)
        {
            DestinationTableName = tableName,
            BatchSize = batch.Rows.Count,
            EnableStreaming = true
        };

        bulkCopy.ColumnMappings.Add("IDPolizza", "IDPolizza");
        bulkCopy.ColumnMappings.Add("FileName", "FileName");
        bulkCopy.ColumnMappings.Add("Path", "Path");
        bulkCopy.ColumnMappings.Add("FullPath", "FullPath");

        await bulkCopy.WriteToServerAsync(batch, cancellationToken);
    }

    private static bool IsValidTableName(string tableName)
    {
        return !string.IsNullOrWhiteSpace(tableName) && Regex.IsMatch(tableName, "^[A-Za-z_][A-Za-z0-9_]*$");
    }

    private void UpdateProgress(int processed, int total)
    {
        Dispatcher.Invoke(() =>
        {
            Progress.Value = total == 0 ? 0 : processed * 100.0 / total;
        });
    }

    private void AppendLog(string message)
    {
        Dispatcher.Invoke(() =>
        {
            LogTextBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
            LogTextBox.ScrollToEnd();
        });
    }
}
