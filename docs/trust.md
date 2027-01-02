# Trust: what TrueBalance does with your data

Written in plain words for anyone to read. Claims about Windows and about the encryption library are checked against the maker's own documentation, with a tag naming the source. A shipped claim names the test that locks it, on its own line as `Test: Class.Method`. A claim that is not shipped yet is a line that says `planned`. Last checked: 2026-12-17. A line tagged `[Tested]` names a test that asserts it; a line tagged `[Inferred]` is reasoning with no test behind it yet.

TrueBalance is recordkeeping support only. It is not tax or legal advice.

## What TrueBalance does

TrueBalance is a bookkeeping app for small businesses and households. It keeps double-entry books that must balance, imports bank and card statements, and turns what you post into reports and a yearly packet a CPA can use to prepare tax returns. It runs on your Windows PC. The books are cash basis. There are no invoices, bills or aging reports for now. Choosing "accrual" only changes the label stated on reports and the CPA packet; it changes no number.

Test: LedgerTests.Balanced_entry_posts

## Where your data lives

Everything TrueBalance saves stays in one folder on your PC:

`%LOCALAPPDATA%\TrueBalance`

That is the per-user local application data folder Windows gives your account (`C:\Users\<your name>\AppData\Local\TrueBalance`) [Moderate 1/1 — Microsoft documents `LocalApplicationData` as the per-user, non-roaming application data folder: https://learn.microsoft.com/en-us/dotnet/api/system.environment.specialfolder].

The folder holds the books file (`truebalance.db`), the document vault, the masking key, and log files. Nothing is written next to the program itself [Tested]. The one thing the program does outside this folder is unpack a few helper files into your temp folder; see "How to remove everything".

Test: DesktopDataTests.The_default_folder_is_under_local_appdata
Test: DesktopDataTests.Every_desktop_path_lives_under_the_data_folder

## Your books file is encrypted

The books file is encrypted as a whole; it cannot be read without its key. The encryption is SQLite3 Multiple Ciphers, and the app uses the library's default cipher, which its own documentation calls ChaCha20-Poly1305 and its recommended default [Moderate 1/1 — https://utelle.github.io/SQLite3MultipleCiphers/].

Desktop mode still opens that encrypted file when a `.env` file or `ConnectionStrings:DefaultConnection` is present. It does not switch the books to another database [Tested, Windows job only].

How opening it works, in plain words:

- Until you set a passphrase, the file's key is scrambled with Windows' own data protection for your user account (DPAPI). Someone who copies the folder to another account cannot open your books. DPAPI protection for the current user can only be undone by processes running as that user [High 2/2 — https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata.protect and https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.dataprotectionscope].
- Once you set a passphrase (step 2, "Lock them"), the key is sealed by your passphrase instead, and the Windows-scrambled copy is deleted. From then on the books open only through your passphrase. Locking TrueBalance closes and locks the books. A wrong key does not open the file [Tested].
- The key never goes into a log, a web address, a settings file, or a connection string that gets logged.

Test: EncryptedSqliteKeyTests.Opening_the_file_with_a_wrong_key_fails
Test: BooksKeyStoreTests.Creating_the_vault_rewraps_the_books_key_and_deletes_the_dpapi_file
Test: DesktopStoreTests.A_postgres_connection_string_still_opens_the_encrypted_sqlite_store
Test: BooksKeyStoreTests.Locking_the_books_makes_the_database_unavailable_until_the_vault_unlocks_with_dpapi_keys

## If you lose your passphrase and your recovery code

You lose the books. There is no back door, and nobody can recover them for you. Write the recovery code down and keep it somewhere safe when the app shows it. (The recovery code exists so a forgotten passphrase can be reset once; losing both means the data is gone.)

Test: VaultTests.A_wrong_passphrase_fails_closed
Test: VaultRecoveryTests.Recovery_sets_a_new_passphrase_and_every_file_still_opens

## What is masked, tokenized, or sealed

- Masked [Tested]: personal details are masked before anything reaches the app's own log file or an error message; the log writer runs through the masking redaction provider (`OfflineCPA/src/Backend/Program.cs`).
- Tokenized: tax IDs and account numbers found in imported text are replaced by a token that keeps the last four digits and a fingerprint made with the masking key, not the number. Vendor tax IDs are different: TrueBalance keeps only the last four digits and the date you received the W-9. It keeps no full ID and no fingerprint of it. The full ID stays on your signed paper W-9, which you keep for four years [Moderate 1/1: https://www.irs.gov/businesses/small-businesses-self-employed/forms-and-associated-taxes-for-independent-contractors]. Backups made before this version may still hold the older sealed ID. Your preparer needs the full number from the W-9.
- Sealed: documents you upload are encrypted in the vault under a data key wrapped by your passphrase (`docs/adr/0006-encrypted-sqlite-default-store.md`, the vault key wrapping).
- The masking key itself is protected the same Windows way (DPAPI) in the Windows app, so a copied data folder cannot be used to work tokens back into numbers. In Docker/server mode it stays a plain key file on the server.

Test: DesktopLogTests.A_desktop_log_line_with_raw_pii_comes_out_masked
Test: PiiPolicyTests.Tokens_keep_last_four_digits_and_a_fingerprint
Test: VaultTests.A_stored_document_reads_back_after_a_new_unlock_and_stays_encrypted_on_disk
Test: DpapiFingerprintKeyStoreTests.The_key_file_on_disk_is_not_the_raw_key

## Nothing goes to the internet

- No code in the app creates its own web client. Only the network gate (which is closed by default) and the `--self-test` check, which talks to `127.0.0.1` and nowhere else, may [Tested]. While the main flows run, the test process opens no socket to a non-loopback address on Linux or Windows [Tested]. The PDF library, in all of its assemblies, has no reference to a network assembly [Tested].
- The app's server answers only on your own PC, at `127.0.0.1`, and only TrueBalance's own screens can talk to it (`OfflineCPA/src/Backend/Security/LocalRequestGuardMiddleware.cs`).
- The window sets WebView2 `IsReputationCheckingRequired` to false before the first navigation. Microsoft documents that SmartScreen is on by default in the runtime and sends user information to Microsoft unless the app turns it off, and that when this is false for every WebView2 sharing the user data folder, SmartScreen is disabled (a Windows SmartScreen setting can still override it) [High 3/3 — https://learn.microsoft.com/microsoft-edge/webview2/concepts/data-privacy and https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2settings.isreputationcheckingrequired]. The same reference documents the other host settings this window turns off: developer tools, default context menus, browser accelerator keys, host objects, zoom control, pinch zoom, swipe navigation, the status bar, password autosave, and general autofill. That the window sets each of these switches before the first navigation is a source check [Tested: DesktopStoreTests.Desktop_source_has_no_HttpClient_except_the_self_test].
- TrueBalance's own code has no telemetry, no update check, no account and no cloud sync, and outbound calls from app code are blocked by default behind the network gate (`OfflineCPA/src/Application/Networking/INetworkGate.cs`). The Microsoft WebView2 runtime that draws the window is not fully controllable: the W1c QA run on main `9e167f8` (Dec 18) measured the app's own process holding only loopback sockets while the runtime held an established outbound TLS connection to a Microsoft IP (40.99.227.178:443) [Tested], and Microsoft documents that the runtime collects required diagnostic data that an app cannot fully turn off [Moderate 1/1 — https://learn.microsoft.com/microsoft-edge/webview2/concepts/data-privacy]. So the app claims only what is measured: TrueBalance never sends your books anywhere; the Windows web component may send Microsoft its own diagnostic data.
- There is no AI. The backend registers no assistant of any kind, and no text you type leaves your PC.

Test: LocalRequestGuardTests.A_foreign_host_gets_421_and_reaches_no_endpoint
Test: NavigationGuardTests.Cancels_another_host_or_scheme
Test: NetworkGateTests.Default_settings_deny_every_request_and_log_it
Test: AdapterModuleTests.No_IAiAssist_implementation_is_registered
Test: DesktopStoreTests.Desktop_source_has_no_HttpClient_except_the_self_test
Test: NoRawHttpClientTests.Only_the_gate_and_the_self_test_create_http_clients
Test: NetworkSentinelTests.Main_flows_open_no_network_sockets
Test: NoRawHttpClientTests.The_pdf_library_references_no_network_assemblies

## Windows will warn you when you run it

The exe is unsigned: it carries no code-signing certificate. Windows shows a SmartScreen warning for a downloaded program it does not know: an unsigned file starts with zero reputation, so a warning on first run is expected, not a sign of a problem [High 2/2 — https://learn.microsoft.com/en-us/windows/security/operating-system-security/virus-and-threat-protection/microsoft-defender-smartscreen/ and https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation].

Smart App Control on Windows 11 may block an unsigned file [Moderate 1/1 — Microsoft says it blocks unknown, unsigned code by default: https://learn.microsoft.com/windows/apps/develop/smart-app-control/overview]. A checksum from the same release page catches a damaged download, not a replaced release.

How to check your download:

1. On the release page for the version, open the file named `SHA256SUMS`. It has one line for `TrueBalance.exe` and one for `TrueBalance.zip`. Each line is a SHA-256 number, two spaces, then the file name. A release is a draft until the owner publishes it, so check it before you download.
2. On your PC, open PowerShell in the folder with the download and run `Get-FileHash TrueBalance.exe -Algorithm SHA256`. It prints the file's SHA-256 hash [Moderate 1/1 — https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.utility/get-filehash].
3. Compare the two numbers. PowerShell prints capital letters and `SHA256SUMS` uses small ones, so compare ignoring case. If they match, your file is the one that `SHA256SUMS` describes, undamaged. A match does not prove who built the file or that the release was not replaced. [Inferred] Nothing in the repo runs this comparison for you; it is a manual step.

Test: DesktopStoreTests.Desktop_source_has_no_HttpClient_except_the_self_test

## How to remove everything

Close TrueBalance, then delete three things: the folder `%LOCALAPPDATA%\TrueBalance`, the `TrueBalance.exe` file you downloaded, and the folder `%TEMP%\.net\TrueBalance`. The first removes your books, your documents, every key, and the logs. The last one holds a few helper programs (the encryption library and the WebView2 loader) that a single-file .NET app unpacks into your temp folder the first time it runs [Inferred — we ran the published exe once and listed that folder; no test runs the exe. `TrustPageTests` only keeps this page and the project setting in step]. They hold none of your data, and Windows' temp cleanup may remove them for you, but they are not inside the data folder, so we do not promise that deleting the data folder and the exe alone leaves nothing behind.

Test: DesktopDataTests.Every_desktop_path_lives_under_the_data_folder
Test: TrustPageTests.The_trust_page_names_the_temp_folder_the_single_file_app_unpacks_into

## What ships in the app

- Swagger, the developer page that lists the server's routes, is built into Debug builds only. The Release test run checks that the backend assembly has no reference to Swashbuckle and that no Swashbuckle file sits in the test output folder [Tested]. We also looked in the published exe's folder by hand and found no Swashbuckle file [Inferred]; the package name still appears in the build's dependency list, which is only a list of names.
- Every project pins its NuGet packages in a `packages.lock.json`, and the build and release jobs restore in locked mode, so a changed or swapped package fails the build [Tested for the lock files; the locked restore is checked by the workflow check script, not by a unit test].
- PDFs are read by the official PdfPig package at its stable version, in your own process. An earlier build used a prerelease copy published by someone else; it was replaced because the official package has a stable release that passes the same PDF tests.

Test: ReleaseContentsTests.Swagger_is_wired_for_Debug_builds_only
Test: ReleaseContentsTests.A_Release_backend_does_not_reference_swashbuckle
Test: ReleaseContentsTests.Every_project_has_a_lock_file_and_pdfs_use_the_official_package

## Not tax or legal advice

TrueBalance keeps records. It does not tell you what to file, and nothing in it is tax or legal advice. Use the packet with a CPA or a qualified professional.

Test: ReportTests.The_cpa_packet_lists_its_reports_and_chart_of_accounts_including_the_1099_summary_the_reconciliation_and_no_raw_pii
