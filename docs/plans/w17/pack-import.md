# Pack: TD-183 import gaps

Owner decisions (fixed, do not change):
1. The import uses the exact column mapping the user confirmed on the preview, for CSV and PDF alike, built on the same matcher the preview uses. A header such as "Transaction Date" imports without a saved bank profile. A column that won't be imported is named on the confirm step ("Running Balance will not be imported"). No column is dropped silently.
2. A saved layout is keyed by file format plus fingerprint. A CSV layout never applies to a PDF. The API refuses a layout whose format doesn't match the file, with a plain error.
3. DOCX and HTML with two or more tables: the confirm step says how many tables were found and has one select to pick the table (first preselected). Nothing is read or skipped silently.

Where to look
- `OfflineCPA/src/Application/Imports/ImportUseCases.cs`
- `OfflineCPA/src/Application/Interfaces/IStatementImporter.cs`
- `OfflineCPA/src/Infrastructure/Papers/Readers/ReaderStatementImporter.cs`
- `OfflineCPA/src/Application/Papers/` (MapGuesser, LinesAsColumns, PaperTemplateMap, PaperUseCases, TemplateFix, Headers)
- `OfflineCPA/src/Domain/Entities/PaperTemplate.cs` (already has `Format` and `LayoutFingerprint`, so expect no migration)

Acceptance (every line needs a test)
- A CSV fixture and a PDF fixture with "Transaction Date" and "Running Balance": both import, and the confirm step names Running Balance.
- Screen test with the real response shape.
- A CSV layout is not applied to a PDF, and the API refuses a mismatched layout.
- Two-table DOCX and HTML fixtures: the count is shown, the picked table is the one read.
- Synthetic data only.
