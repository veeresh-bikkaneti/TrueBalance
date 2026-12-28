# What TrueBalance never does

Trust is easier to give when someone tells you exactly what they don't do. So here's the list, and where it stops.

## It never sends your books anywhere

- **No internet.** The app's own server listens only on your PC, at 127.0.0.1, and only TrueBalance's own screens can talk to it.
- **No telemetry, no update check, no account, no cloud sync.** Nothing phones home to report how you use it.
- **No AI on your data.** The program has no assistant, and no text you type leaves your PC.
- **Books stay in one folder** on your PC: `%LOCALAPPDATA%\TrueBalance`. Nothing is written next to the program itself.
- **Personal details are masked** before they reach the app's own log file or an error message.

## It encrypts what it keeps

- Your books file is encrypted as a whole.
- Documents you upload are sealed in the vault, under a key your passphrase protects.
- A vendor's tax ID is kept as its last four digits only, along with the date you received the W-9. TrueBalance keeps no full tax ID. The full number stays on the signed W-9 you received.
- Backups made before this version may still hold an older sealed copy of a full tax ID. Keep those backups as carefully as your passphrase.

## The honest exception

Windows draws TrueBalance's window with a built-in web component called WebView2. That component is Microsoft's, not ours, and it may send Microsoft its own diagnostic data. TrueBalance can't fully switch that off. What we promise is narrower and checkable: **TrueBalance never sends your books anywhere.**

## What it's not

TrueBalance is recordkeeping support only. It's not tax advice and not legal advice. It keeps the records and organizes them. The decisions belong to you and the professional you work with.
