# TrueBalance W1: smoke-test TrueBalance.exe on Veeresh's Windows PC

For: a Claude Code session running **on Veeresh's own Windows 10 or 11 PC** (not a cloud session), with `gh` signed in to GitHub. No code changes, no branch, no PR. You check the exe that CI built from main, Veeresh clicks through the window, and you report pass or fail.
Token cap: 30k counted (uncached input plus output) | Turn cap: 15 | Estimate: 18k, 10 turns | Helpers: none
Start every reply with `Turn n of 15`. At 80% of either cap, say so and skip check 9. At a cap, stop and report what you have.

## Safety rules (read first)

- Use PowerShell as the normal user. Never run anything as administrator. Never turn off SmartScreen, Defender or any other protection.
- The only network use is `gh` downloading the CI artifact. Nothing else goes to the internet.
- Never ask Veeresh to type a passphrase or recovery code into this chat. He types them only into the TrueBalance window. Use made-up test data only (a pretend business), never his real books or papers.
- Write files only in a new folder `%USERPROFILE%\Downloads\TrueBalance-W1` and, through the app itself, in `%LOCALAPPDATA%\TrueBalance`. Don't change or delete anything else.
- Never print the contents of any key file, the database or the logs. Print only sizes, the first bytes as hex where a check says so, and yes or no answers.

## Steps

1. **Data folder must be new.** If `%LOCALAPPDATA%\TrueBalance` already exists, stop and ask Veeresh whether it holds anything he wants to keep. Don't touch it until he answers. If he says it's a throwaway test, rename it to `TrueBalance.old-<yyyyMMdd-HHmm>` (don't delete it).
2. **Find the build.** `gh run list -R veeresh-bikkaneti/TrueBalance --branch main --workflow ci.yml --status success --limit 5 --json databaseId,headSha,createdAt`. Use the newest run whose `headSha` starts with `0ccbc92` or is newer on main. Say which run and SHA you picked.
3. **Download and check it.** `gh run download <run id> -R veeresh-bikkaneti/TrueBalance -n TrueBalance.exe -D "$env:USERPROFILE\Downloads\TrueBalance-W1"`. Print the exe's size and `Get-FileHash -Algorithm SHA256`. Also print the artifact's `digest` from `gh api repos/veeresh-bikkaneti/TrueBalance/actions/runs/<run id>/artifacts`. Tell Veeresh he can compare the exe hash with the one in that run's job summary on GitHub (`TrueBalance.exe SHA-256:` line).
4. **Self-test.** Run `.\TrueBalance.exe --self-test` from that folder and print its output and exit code. Exit 0 and "Self-test passed." is a pass. If SmartScreen or Defender blocks it, stop and tell Veeresh what Windows showed; don't work around it.
5. **Veeresh clicks through (you wait).** Ask him to do these in order, then tell you "done" or what went wrong:
   1. Double-click `TrueBalance.exe`. If SmartScreen shows "Windows protected your PC", that is expected for an unsigned exe: he chooses More info, then Run anyway, only if the hash check in step 3 looked right to him.
   2. Step 1: set up books for a pretend business with any chart.
   3. Step 2: set a test passphrase of 12 or more characters and keep the recovery code somewhere temporary.
   4. Leave the window open and tell you, so you can run step 6.
   5. After step 6: lock the books, then unlock them with the test passphrase. The screens come back.
   6. Close the window.
6. **While the window is open:** find the `TrueBalance` process and list its TCP connections with `Get-NetTCPConnection -OwningProcess <pid>`. Pass: every listening socket is on `127.0.0.1`, and no connection goes to any address other than `127.0.0.1`.
7. **After the window is closed:** the `TrueBalance` process is gone within 15 seconds.
8. **Look at the data folder** `%LOCALAPPDATA%\TrueBalance` (sizes and yes or no only):
   - `icacls` on the folder: only Veeresh's own account (plus SYSTEM and Administrators, if Windows adds them by default) has access, and inheritance from the parent is off. Report exactly which accounts are listed.
   - `truebalance.db` exists, and its first 16 bytes are **not** the plain SQLite header `SQLite format 3` followed by a zero byte. Print the first 16 bytes as hex.
   - `truebalance.bookskey.vault` exists and `truebalance.bookskey.machine` does **not** (the vault has sealed the books key).
   - The masking key file `pii-fingerprint.key` is larger than 32 bytes, so it is wrapped, not the raw key.
   - The `logs` folder exists; search the log files for the pretend business name Veeresh typed (ask him for it) and report only whether it appears. It must not.
9. **Second start.** Ask Veeresh to start the exe again: it should open on the unlock screen (step 2's route), not on setup. He unlocks and closes it.

## Report back (short)

Line 1: PASS or FAIL, the run id and SHA you tested, and the exe's SHA-256. Then one line per check (1 to 9) with pass, fail or skipped and the one fact behind it. If anything failed, say exactly what Veeresh saw or what the command printed, with no file contents. End by asking whether to rename the test data folder to `TrueBalance.test-<yyyyMMdd-HHmm>` so his real books start fresh, and do it only on his yes.

End with `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure. Never name a vendor or an AI model in anything you write. Recordkeeping support only, not tax or legal advice.
