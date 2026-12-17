---
checked:
  OfflineCPA/src/Backend/Endpoints/PrivacyEndpoints.cs: 9f9c44b286ea7278475726fe98ad6a1b604ce3bf
  OfflineCPA/src/Application/Privacy/GetPrivacyChecks.cs: 21c5f97bd7cb8873073d8fb7f636938210ed38aa
  OfflineCPA/src/Application/Privacy/PrivacySummary.cs: dee52828340f146c525fdfb2f45e4d6a748e8663
  OfflineCPA/frontend/src/features/intake/route.tsx: 250d747cdf520120888035e6d7bb7b1cb4155c4e
  OfflineCPA/frontend/src/features/intake/FolderScreen.tsx: 57160995829ba70e0c8458857b14403f113845c0
  OfflineCPA/frontend/src/features/intake/api.ts: 9ecdaaf3d278865b8e44b7000297668ea7f15996
  OfflineCPA/frontend/src/features/intake/handoff.ts: b33647b9c11867e33c890ed960488572e707abb2
  OfflineCPA/frontend/src/features/intake/PrivacyScreen.tsx: 0809ba4cb53db96938ce8dad9f0df470c5e8d2b0
  OfflineCPA/tests/TrueBalance.Tests/Privacy/PrivacyCheckTests.cs: a4b102f9e09ee00c8694910ee8e7e2e4417ac5fd
---
# Privacy check

Step 4 is a look-over, not a lecture. The books already hide personal details before anything is stored. This screen shows that work, then waits until you say you looked.

## Summary route

`GET /api/privacy/checks` takes the upload ids the screen already holds. `uploads` is a comma-separated list of those ids. A file name, or anything that is not an id, is refused with "One of the upload ids could not be read." and the reply does not repeat what was sent (repo: OfflineCPA/src/Backend/Endpoints/PrivacyEndpoints.cs#L24-L42). An empty list returns an empty summary.

The use case asks the vault to unlock first, so a locked vault still says "Unlock the books first." (repo: OfflineCPA/src/Application/Privacy/GetPrivacyChecks.cs#L20-L36). The vault opens a stored file by id and extension, and there is no new table, so each allowed extension is tried (repo: OfflineCPA/src/Application/Privacy/GetPrivacyChecks.cs#L16-L36). Text comes from the PDF parser, or from the statement text itself when the file is CSV, OFX or QFX (repo: OfflineCPA/src/Backend/Endpoints/PrivacyEndpoints.cs#L66-L104). `MaskDetailed` supplies the matches. Five rows are counted: tax IDs, account numbers (a card or a routing number counts here too), addresses, phone numbers and emails. A date of birth is masked and left off the tally (repo: OfflineCPA/src/Application/Privacy/PrivacySummary.cs#L63-L84). Each preview item is the kind, the last four digits when that kind keeps them, and the token. The preview line is the kind plus the token, never the surrounding file text, and it stops at 50 items. The counts include every match (repo: OfflineCPA/src/Application/Privacy/GetPrivacyChecks.cs#L86-L115). A file that will not open says "The file could not be read.", "TrueBalance can't read that file for the privacy check.", or "That file is not in the books."

## Screen

Step 3, choose a folder, and step 4, privacy check, share one feature folder (repo: OfflineCPA/frontend/src/features/intake/route.tsx#L1-L27). The folder picker is `showDirectoryPicker` in read mode ([MDN Window.showDirectoryPicker](https://developer.mozilla.org/en-US/docs/Web/API/Window/showDirectoryPicker)). WebView2 can carry a file-system handle ([Microsoft Learn WebView2 overview](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/overview-features-apis)), and that page does not say the directory picker itself is switched on. Data not available. [Moderate 1/2]. If the picker is missing or fails for any reason other than the person cancelling, the screen asks for files instead, and that path works either way (repo: OfflineCPA/frontend/src/features/intake/FolderScreen.tsx#L79-L114). Types other than CSV, OFX, QFX and PDF are shown as skipped and never sent. "Run the privacy check on N files" posts each ticked file to the existing upload route, one at a time (repo: OfflineCPA/frontend/src/features/intake/api.ts#L41-L66) (repo: OfflineCPA/frontend/src/features/intake/FolderScreen.tsx#L127-L149). A failed file shows its error and the rest still go. "Unlock the books first." links to step 2. File names stay on this screen. The ids sit in memory for step 4 and never go in the address (repo: OfflineCPA/frontend/src/features/intake/handoff.ts#L1-L14).

Step 4 asks for the summary (repo: OfflineCPA/frontend/src/features/intake/api.ts#L68-L70). With motion allowed it walks Read, Find, Mask and You check, counts the tally up, and offers "Skip to the result" and "Watch again". Reduced motion shows the result at once (repo: OfflineCPA/frontend/src/features/intake/PrivacyScreen.tsx#L16-L23) (repo: OfflineCPA/frontend/src/features/intake/PrivacyScreen.tsx#L249-L283). "Next: sort and post" stays disabled until "I looked over what was found and hidden". "Something was missed? Hide it yourself" is shown and disabled, with a note that the step comes later. The sheet footer says "No AI, no internet. Masking runs on this PC".

## Tests

`PrivacyCheckTests` counts a fake form and a fake statement, refuses a locked vault, and refuses a file name in the query (repo: OfflineCPA/tests/TrueBalance.Tests/Privacy/PrivacyCheckTests.cs#L23-L40). The screen tests cover the file fallback, a failed upload, the disabled next button, and reduced motion.

## Where it sits

The upload route is the one from [[uploads]]. Masking rules stay in [[pii-masking]]. Step 5, sort and post, is on [[statement-import]].

## What the folder step claims

The folder screen names only the types the inbox truly reads: CSV, OFX and QFX statements, and PDF statements. Tax forms are not read there; the Paper inbox names them as a separate step (repo: OfflineCPA/frontend/src/features/intake/FolderScreen.tsx#L201-L211).