# Trust: what TrueBalance does with your data

Written in plain words for anyone to read. Claims about Windows and about the encryption library are checked against the maker's own documentation, with a tag naming the source. A shipped claim names the test that locks it, on its own line as `Test: Class.Method`. A claim that is not shipped yet is a line that says `planned`. Last checked: 2026-12-12.

TrueBalance is recordkeeping support only. It is not tax or legal advice.

## What TrueBalance does

TrueBalance is a bookkeeping app for small businesses and households. It keeps double-entry books that must balance, imports bank and card statements, and turns what you post into reports and a yearly packet a CPA can use to prepare tax returns. It runs on your Windows PC.

Test: LedgerTests.Balanced_entry_posts

## Where your data lives

Everything TrueBalance saves stays in one folder on your PC:

`%LOCALAPPDATA%\TrueBalance`

That is the per-user local application data folder Windows gives your account (`C:\Users\<your name>\AppData\Local\TrueBalance`) [Moderate 1/1 — Microsoft documents `LocalApplicationData` as the per-user, non-roaming application data folder: https://learn.microsoft.com/en-us/dotnet/api/system.environment.specialfolder].

The folder holds the books file (`truebalance.db`), the document vault, the masking key, and log files. Nothing is written next to the program itself.

Test: DesktopDataTests.The_default_folder_is_under_local_appdata
Test: DesktopDataTests.Every_desktop_path_lives_under_the_data_folder

## Your books file is encrypted

The books file is encrypted as a whole; it cannot be read without its key. The encryption is SQLite3 Multiple Ciphers, and the app uses the library's default cipher, which its own documentation calls ChaCha20-Poly1305 and its recommended default [Moderate 1/1 — https://utelle.github.io/SQLite3MultipleCiphers/].

Desktop mode still opens that encrypted file when a `.env` file or `ConnectionStrings:DefaultConnection` is present. It does not switch the books to another database.

How opening it works, in plain words:

- Until you set a passphrase, the file's key is scrambled with Windows' own data protection for your user account (DPAPI). Someone who copies the folder to another account cannot open your books. DPAPI protection for the current user can only be undone by processes running as that user [High 2/2 — https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata.protect and https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.dataprotectionscope].
- Once you set a passphrase (step 2, "Lock them"), the key is sealed by your passphrase instead, and the Windows-scrambled copy is deleted. From then on the books open only through your passphrase. Locking TrueBalance closes and locks the books.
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

- Masked: personal details are masked before anything reaches a log or an error message; the log writer runs through the masking redaction provider (`OfflineCPA/src/Backend/Program.cs`).
- Tokenized: tax IDs and account numbers are never shown in full. Screens show only the kind and the last four digits, and what is stored is a fingerprint made with the masking key, not the number (`OfflineCPA/src/Infrastructure/Migrations/20261202140407_Vendors.cs`).
- Sealed: documents you upload are encrypted in the vault under a data key wrapped by your passphrase (`docs/adr/0006-encrypted-sqlite-default-store.md`, the vault key wrapping).
- The masking key itself is protected the same Windows way (DPAPI) in the Windows app, so a copied data folder cannot be used to work tokens back into numbers. In Docker/server mode it stays a plain key file on the server.

Test: DesktopLogTests.A_desktop_log_line_with_raw_pii_comes_out_masked
Test: PiiPolicyTests.Tokens_keep_last_four_digits_and_a_fingerprint
Test: VaultTests.A_stored_document_reads_back_after_a_new_unlock_and_stays_encrypted_on_disk
Test: DpapiFingerprintKeyStoreTests.The_key_file_on_disk_is_not_the_raw_key

## Nothing goes to the internet

- The app's server answers only on your own PC, at `127.0.0.1`, and only TrueBalance's own screens can talk to it (`OfflineCPA/src/Backend/Security/LocalRequestGuardMiddleware.cs`).
- The window sets WebView2 `IsReputationCheckingRequired` to false. Microsoft documents that when this is false for every WebView2 sharing the user data folder, SmartScreen is disabled, and that a Windows SmartScreen setting can still override it. The same page documents the other host settings this window turns off: developer tools, default context menus, browser accelerator keys, host objects, zoom control, pinch zoom, swipe navigation, the status bar, password autosave, and general autofill [High 1/1 — https://learn.microsoft.com/en-us/microsoft-edge/webview2/reference/winrt/microsoft_web_webview2_core/corewebview2settings]. This does not claim the WebView2 runtime update service is off.
- There is no telemetry, no update check, no account, no cloud sync. Outbound network calls are blocked by default behind the network gate (`OfflineCPA/src/Application/Networking/INetworkGate.cs`).
- There is no AI. The backend registers no assistant of any kind, and no text you type leaves your PC.

Test: LocalRequestGuardTests.A_foreign_host_gets_421_and_reaches_no_endpoint
Test: NavigationGuardTests.Cancels_another_host_or_scheme
Test: NetworkGateTests.Default_settings_deny_every_request_and_log_it
Test: AdapterModuleTests.No_IAiAssist_implementation_is_registered
Test: DesktopStoreTests.Desktop_source_has_no_HttpClient_except_the_self_test

## Windows will warn you when you run it

The download is not signed with a certificate Windows recognizes. Windows shows a SmartScreen warning for a downloaded program it does not know: an unsigned file starts with zero reputation, so a warning on first run is expected, not a sign of a problem [High 2/2 — https://learn.microsoft.com/en-us/windows/security/operating-system-security/virus-and-threat-protection/microsoft-defender-smartscreen/ and https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation].

How to check your download:

1. On the release page for the version, open the file named `SHA256SUMS`. It has one line for `TrueBalance.exe` and one for `TrueBalance.zip`. Each line is a SHA-256 number, two spaces, then the file name. A release is a draft until the owner publishes it, so check it before you download.
2. On your PC, open PowerShell in the folder with the download and run `Get-FileHash TrueBalance.exe -Algorithm SHA256`. It prints the file's SHA-256 hash [Moderate 1/1 — https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.utility/get-filehash].
3. Compare the two numbers. PowerShell prints capital letters and `SHA256SUMS` uses small ones, so compare ignoring case. If they match, you have the file the release build produced. [Inferred] Nothing in the repo runs this comparison for you; it is a manual step.

Test: DesktopStoreTests.Desktop_source_has_no_HttpClient_except_the_self_test

## How to remove everything

Close TrueBalance, then delete two things: the folder `%LOCALAPPDATA%\TrueBalance` and the `TrueBalance.exe` file you downloaded. That removes your books, your documents, every key, and the logs. Nothing is left anywhere else.

Test: DesktopDataTests.Every_desktop_path_lives_under_the_data_folder

## Not tax or legal advice

TrueBalance keeps records. It does not tell you what to file, and nothing in it is tax or legal advice. Use the packet with a CPA or a qualified professional.

Test: ReportTests.The_cpa_packet_lists_nine_reports_including_the_1099_summary_and_no_raw_pii
