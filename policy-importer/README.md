# Importatore certificati di polizza

Strumento WPF (.NET 8) per popolare una tabella SQL Server con i metadati dei PDF di polizza presenti in una cartella.

## Requisiti
- Windows con .NET 8 SDK
- Accesso a SQL Server
- Permessi di lettura sulla cartella che contiene i PDF

## Campi memorizzati
- **IDPolizza** (`INT`): nome del file senza estensione, convertibile in intero
- **FileName**: nome completo del file con estensione
- **Path**: cartella che contiene il file
- **FullPath**: percorso completo (`Path + FileName`)

## Utilizzo
1. Apri il progetto con `dotnet build` o da Visual Studio.
2. Inserisci la cartella radice dei PDF, la connection string SQL Server e il nome della tabella di destinazione.
3. Premi **Avvia import** per avviare la scansione ricorsiva e il caricamento a batch tramite `SqlBulkCopy`.
4. Durante l'import puoi usare **Annulla** per interrompere il processo.

La tabella viene creata automaticamente (se assente) con `IDPolizza` come `INT` e un indice su `IDPolizza`.
