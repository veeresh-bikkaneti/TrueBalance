# TrueBalance on Android: the port plan

Good news first: the books engine does not care that it is on a phone. The work is mostly the doorway between React and .NET. See the ADR for why, and `docs/plans/x2/A-android.md` for the first slice.

**Synthetic data only for now.** Android books have no backup path. Lose or reset the phone and the books are gone, so a backup slice (TD-156) comes before anyone types in a real number.

Status of the first slice (2026-12-27, synthetic data, x86_64 emulator, Release APK):

- [Tested] Vault setup, books setup, one posted entry, force-stop, unlock, trial balance $0.00 off.
- [Tested] Wrong passphrase refused; books routes refused while locked.
- [Tested] No INTERNET permission, no TCP or UDP socket owned by the app, database header is not plain SQLite, backups off.
- arm64-v8a compiles only. It has not run on a device.
- Open: there is no Home screen yet (slice 2), so "Home shows" is untested.

**Must risks before real data:** the PII fingerprint key is stored unwrapped, and the books key is raw between creation and vault seal (ADR 0013, slice 6).

## Slices
An "agent run" is one focused agent session ending in a reviewable draft PR. Estimates are [Inferred] guesses, not measurements.

| # | Slice | Done when | Runs |
|---|---|---|---|
| 1 | Spike: host, encrypted store, bridge | Release APK without INTERNET creates, closes and reopens encrypted books on an emulator; one bridge round trip; no listening socket | 1 |
| 2 | React boots in the app | Built frontend shows its first screen through a transport seam in `shared/api.ts`; default web transport test unchanged and green | 1 |
| 3 | Dispatcher and parity tests | Same request gives same status and JSON from server and dispatcher, including dates, error masking, unlock throttle, unfinished-restore refusal, key drop on lock | 2 |
| 4 | Money path | From fresh books: unlock, Home, post one entry, trial balance $0.00 off; wrong passphrase refused; interrupted setup finishes on relaunch | 1 |
| 5 | Backup and restore (TD-156) | A backup made on the phone restores on a wiped phone and on Windows, with no INTERNET permission. Needs an OKed mockup | 2-3 |
| 6 | Key protection | Fingerprint key wrapped with Android Keystore; lock on app background; nothing sensitive in logcat | 1 |
| 7 | All other routes | Every route the screens call is bridged, by sharing handlers with the server, with parity tests | 4-6 |
| 8 | Files: uploads, papers, exports | Pick a file, add a paper, export a report, using Android's file picker; no broad storage permission | 2-3 |
| 9 | Phone fit | 390px screens pass on a real device; back button and keyboard behave. Needs an OKed mockup | 2 |
| 10 | Ship shape | Trimming or a written reason not to, signed arm64 APK, 16 KB page check, install guide, CI job | 2 |

Total: 18 to 22 runs, plus one owner review per slice.

## When could Windows and Android both ship?
**2027-02-08 to 2027-03-15** [Inferred]. Windows already ships (1.2.4), so Android sets the date. At two or three reviewed slices a week, ten slices take four to six weeks of work; the rest of the range covers review waits, real-device surprises and the owner's mockup approvals. A synthetic-data demo could be ready by mid-January 2027. If slice 1, 7 or 10 fights back (trimming is the usual troublemaker), take the later date.

## How the emulator run was done
From `OfflineCPA/src/Mobile`, with SDK 10, JDK 21 and an android-36 x86_64 emulator. Signing uses a throwaway keystore (`-p:AndroidKeyStore=true` and its four `AndroidSigning*` properties), left out below. In Git Bash, set `MSYS_NO_PATHCONV=1` before any `adb shell` line that names a `/path`.

```bash
dotnet publish App/App.csproj -c Release
adb install App/bin/Release/net10.0-android/com.truebalance.mobile-Signed.apk
adb shell monkey -p com.truebalance.mobile -c android.intent.category.LAUNCHER 1
adb logcat -d -s tbspike                      # step results
adb shell am force-stop com.truebalance.mobile   # then launch and read logcat again
adb shell pm list packages -U com.truebalance.mobile   # the app's uid
adb shell cat /proc/net/tcp /proc/net/tcp6 /proc/net/udp /proc/net/udp6   # no row with that uid
adb root
adb shell 'head -c 16 /data/data/com.truebalance.mobile/files/books/truebalance.db | od -c'
aapt2 dump permissions <apk>
aapt2 dump xmltree --file AndroidManifest.xml <apk>
# from the repo root
dotnet test OfflineCPA/tests/TrueBalance.Tests
```
