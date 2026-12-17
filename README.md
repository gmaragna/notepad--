# Notepad--

Editor di testo per Windows (WPF, .NET 10) nello stile di Notepad++, con i linguaggi più usati già pronti: SQL, JSON, C#, Java e gli altri dell'elenco qui sotto.

![Notepad--](docs/screenshot.png)

- **Documenti a schede**: ogni file ha la sua scheda; un asterisco segna quelli modificati. Le schede si trascinano per affiancarle o per staccarle dal programma (anche su un altro schermo). Alla chiusura il programma chiede se salvare le modifiche e al riavvio riapre i file che erano aperti.
- **Linguaggi**: il linguaggio si riconosce dall'estensione del file e si cambia dal menu Language. Colori della sintassi per SQL (T-SQL), JSON, C#, Java, JavaScript/TypeScript, XML, HTML, CSS, C/C++, PHP, Python, PowerShell, VB, Markdown, TeX, YAML, INI (anche `.cfg`, `.conf`, `.properties`) e file batch (`.bat`, `.cmd`).
- **Blocchi richiudibili**: le parti tra `{ }` e `[ ]` (C#, Java, JavaScript, JSON, CSS, C++, PHP, PowerShell) e gli elementi di XML e HTML si chiudono dal margine; View → "Fold all" / "Unfold all".
- **JSON**: Tools → "Format JSON" (`Ctrl+Shift+J`) dispone il documento su più righe, "Compact JSON" su una. Lavorano sul testo selezionato o, senza selezione, su tutto il documento. Se il testo non è JSON valido il cursore va sul punto dell'errore. "Format XML" fa lo stesso per l'XML.
- **Cerca e sostituisci**: `Ctrl+F` apre la ricerca nell'angolo dell'editor (`F3` / `Maiusc+F3` successivo e precedente); `Ctrl+H` apre la finestra di sostituzione con maiuscole/minuscole, parola intera ed espressioni regolari. "Replace all" si annulla con un solo `Ctrl+Z`. `Ctrl+G` va a una riga.
- **Commenti**: `Ctrl+Q` commenta le righe selezionate con il segno del linguaggio (`--` in SQL, `//` in C# e Java, `#` in Python, PowerShell e YAML, `;` nei file INI, `REM` nei batch, `<!-- -->` in XML e HTML) e lo toglie se lo hanno già tutte.
- **Codifica**: UTF-8 (con o senza BOM), UTF-16 LE/BE e ANSI sono riconosciute all'apertura e mantenute al salvataggio; dal menu Encoding si sceglie quella del prossimo salvataggio.
- **Fine riga**: la barra di stato mostra Windows (CR LF), Unix (LF) o Mac (CR); Edit → "Line endings" converte il documento.
- **Vista**: a capo automatico, numeri di riga, spazi e tabulazioni visibili, fine riga visibile, zoom con `Ctrl` + rotellina o `Ctrl++` / `Ctrl+-` / `Ctrl+0`. Le scelte sono ricordate.
- **Altro**: duplica riga (`Ctrl+D`), MAIUSCOLE / minuscole (`Ctrl+Maiusc+U` / `Ctrl+U`), selezione rettangolare con `Alt` + trascinamento, file trascinati sulla finestra, file recenti.
- **Barra di stato**: linguaggio, lunghezza e righe, riga / colonna / caratteri selezionati, fine riga, codifica.
- **Interfaccia in inglese**, come [SorayaMS](https://github.com/gmaragna/SorayaMS), da cui riprende l'impianto.

Le impostazioni e l'elenco dei file aperti stanno in `%APPDATA%\Notepad--\settings.json`.

## Avvio

```powershell
dotnet run --project src/Notepad--
```

Per aprire dei file all'avvio:

```powershell
dotnet run --project src/Notepad-- -- query.sql dati.json
```

## Scorciatoie

| Tasti | Azione |
| --- | --- |
| `Ctrl+N` / `Ctrl+O` | nuovo documento / apri |
| `Ctrl+S` / `Ctrl+Alt+S` / `Ctrl+Maiusc+S` | salva / salva con nome / salva tutti |
| `Ctrl+W` | chiudi il documento |
| `Ctrl+F` / `F3` / `Ctrl+H` / `Ctrl+G` | cerca / successivo / sostituisci / vai alla riga |
| `Ctrl+Q` | commenta / togli il commento |
| `Ctrl+D` | duplica la riga |
| `Ctrl+Maiusc+J` | formatta il JSON |

## Componenti

- [AvalonEdit](https://github.com/icsharpcode/AvalonEdit) (licenza MIT): editor, colori della sintassi, blocchi richiudibili.
- [AvalonDock](https://github.com/Dirkster99/AvalonDock) (licenza Ms-PL): schede e finestre ancorabili.
