import{j as o,H as p,F as u,c as y,V as f}from"./shell-BSMJjJon.js";const k=`# Getting started

Welcome! TrueBalance keeps your books on your own PC. No cloud, no account, no waiting on a website. Setup takes a few minutes, and the two things worth slowing down for are your **passphrase** and your **recovery code**.

## 1. Open TrueBalance

The first time you run the program, Windows may show a SmartScreen warning. That's normal for a free program that isn't code-signed yet. If you want to double-check your download first, the "Check your download" article shows how.

## 2. Set up your books

Setup walks you through the steps, one at a time.

## 3. Lock your books with a passphrase

Step 2 asks for a passphrase. This is the password that opens your books. Only this passphrase opens them. Nobody else has a copy, us included, so if you forget it and have no recovery code, the books can't be recovered.

Pick something you can remember, and write it down somewhere safe if you're not sure you'll keep it in your head.

## 4. Make a recovery code

Your passphrase is the everyday key. The recovery code is the spare key for the day you lose the first one. Make it now, while everything still opens. It's in the **Lock and privacy** screen, under **Recovery code**.

- The app shows the code once. It doesn't save it, so write it down right then.
- Put it on paper, somewhere away from this computer. A locked drawer is a good home.
- Don't save it in the same folder as your books, and don't email it to yourself.

The full story is in "Forgot your passphrase?"

## 5. Enter your opening balances

Do this before you post anything. Open **Ledger**, then the **Opening balances** tab, and enter what each account held on the day your books start. Without them, your balances and your first reconciliation won't match the bank.

## 6. Start with your first paper

Once your books are set up, the next stop is the **Paper inbox**. That's where your statements and other papers go in. The "Your daily flow" article walks through it.

## Good habits from day one

- Make a backup once a week. The "Backups and restore" article shows how.
- Lock the books when you step away. Locking closes them until the passphrase is typed again.
- Keep the passphrase and the recovery code apart. One sticky note in one drawer is not a plan.

TrueBalance is recordkeeping support only. It isn't tax advice, so bring your questions about what to file to a CPA or other qualified professional.
`,w=`# Your daily flow

Most of your time in TrueBalance is spent in four places: the **Paper inbox**, **Sort and post**, **Reconcile**, and **Reports**. Here's the path a paper takes, in plain words.

## Step 1: Drop papers into the Paper inbox

Drag a file into the **Paper inbox**. TrueBalance accepts these kinds of files:

- Bank and card statements as **CSV**, **OFX** or **QFX**
- Statements and other documents as **PDF**
- Photos or scans as **PNG**, **JPG** or **JPEG**

The file is stored in your encrypted vault, and TrueBalance reads it on this PC. Your original stays sealed in the vault until you purge it. **Settings**, then **Purge**, permanently deletes stored originals for a year you've locked (a file that a kept receipt or a waiting line still uses is left alone). Your posted numbers stay, but purged files can't be recovered, so read "How long to keep records" in the year-end article first.

If you drop the same file twice, the second copy is flagged as a duplicate and names the file it matches. That's the app keeping you from counting a statement twice.

## Step 2: Tell TrueBalance what it's looking at

For a spreadsheet-style file, the **header row** picker tells TrueBalance which row holds the column names. Lines you don't want, such as a bank's notes at the top, can be marked as skipped.

If you're going to get the same kind of file every month, save it as a **template** on the **Templates** screen. Next time, TrueBalance already knows the columns.

## Step 3: Check the paper, then add it

When a paper's checks show it's ready, press **Add**. For a bank or card statement, Add stages its lines for **Sort and post**. They are not in your books yet. Receipts and expense papers go to **Expenses** instead.

They aren't in your books yet either. Open **Expenses** and press **Post** on each one. An expense you never post is missing from your year-end numbers.

## Step 4: Sort and post

Open **Sort and post**. Go through the lines, match the ones that are already in your books, and post the rest. Posting is what puts a line into your books.

TrueBalance keeps the books in balance. Every posted entry has equal debits and credits, and a month that's been locked refuses new posts. (Locking is covered in the "Year end and your CPA packet" article.)

Posted something wrong? It happens to all of us. Open **Ledger**, then **Register**, find the entry and press **Reverse entry**. Then post it again the right way.

## Step 5: Reconcile each bank and card account

Open **Reconcile**. Pick an account, then type the statement's end date and ending balance. TrueBalance lists the posted lines up to that date. Tick each line your statement shows as cleared, and watch the difference shrink.

**Finish stays off until the difference is $0.00.** When it reads $0.00, press Finish. If you finished too early, you can undo it.

## A realistic week

Monday: drop the week's papers in. Wednesday: sort and post. Last day of the month: reconcile each account. Ten minutes a week beats a weekend of catch-up.

## If you drive for work

Log each trip when it happens: the date, the miles, where you went and the business purpose. Keep your total miles for the year too. A log written at the time is far easier to stand behind than one rebuilt in April ([IRS Publication 463](https://www.irs.gov/publications/p463), recordkeeping chapter) [High 2/2].
`,m=`# Year end and your CPA packet

Year end is less of a cliff and more of a staircase. You walk up it one step at a time: post what's left, reconcile every account, close the year, then hand your CPA the packet.

## Before you close the year

- **Clear the Paper inbox.** The year won't lock while any paper in the inbox is still waiting to be added, whichever year it's from. Add each one, or tick **Leave out on purpose** and give a short reason.
- **Post your expenses.** Open **Expenses** and press **Post** on any that are still waiting.
- **Post everything you can.** Lines still waiting in **Sort and post** don't block the lock. They stay unposted, and they don't get posted by accident.
- **Reconcile every bank and card account** for the year (see "Your daily flow"). Finish stays off until the difference is $0.00.
- **Look at the Reports screen** and check the numbers you'd be surprised to see wrong.

## Close the year

On the **Reports** screen, open **Close the year**, pick the calendar year, press **Lock calendar year** and confirm. That locks all 12 months of that year. Locked months refuse new posts, so a number you've reported can't quietly change under you.

If you need to change a locked period later, you can reopen it. Reopening asks you to type a confirmation phrase first, so it's hard to do by accident. Your preparer may send adjusting entries after they've seen the packet. To post those into a year you've locked, reopen the months they fall in first. Then lock the year again, and make a fresh packet (and a fresh Schedule C map, if you send one) so your preparer isn't working from old figures.

## Make the CPA packet

The CPA packet is a set of 12 reports in one bundle. It includes the 1099 summary and the reconciliation, and it's built so that raw personal details don't end up in it.

Give the packet to your CPA, or to whoever prepares your returns. They decide what goes on the return. TrueBalance keeps the records and organizes them; it doesn't decide what's taxable or what you can deduct.

If you're a sole proprietor, also export the **Schedule C map** from the Reports screen and send it along. The packet has the tax-line summary, but not that report.

## A quick checklist

1. Every paper in the inbox is added or left out on purpose, and the lines and expenses you want are posted.
2. Every bank and card account is reconciled to $0.00.
3. The year is closed.
4. A fresh backup is made (see "Backups and restore").
5. The packet is made and sent to your preparer.
6. If you paid contractors who may need a Form 1099-NEC, your preparer has their full tax IDs from the signed W-9s. Send those separately, by a secure route, and early. TrueBalance keeps only the last four digits, and the copy filed with the IRS can't use a shortened number. Form 1099-NEC is due January 31, or the next business day when that falls on a weekend or legal holiday ([IRS instructions](https://www.irs.gov/instructions/i1099mec), revision 12/2026) [High 1/1].

## How long to keep records

The IRS says it depends on what happened ([How long should I keep records?](https://www.irs.gov/businesses/small-businesses-self-employed/how-long-should-i-keep-records), page updated June 30, 2026) [Moderate 1/1]:

- **3 years** in the ordinary case.
- **3 years** from filing, or **2 years** from paying, whichever is later, if you claim a credit or refund after filing.
- **6 years** if you leave out income that is more than 25% of the gross income on your return.
- **7 years** if you claim a loss from worthless securities or a bad debt.
- **At least 4 years** for employment tax records, after the tax is due or paid, whichever is later.
- **Indefinitely** if you don't file a return, or file a fraudulent one.

Records about property are kept until that period ends for the year you dispose of the property. Think about this before you purge originals or throw out paper, and keep a copy of what matters somewhere that doesn't depend on your passphrase. Your preparer can tell you which case is yours.

TrueBalance is recordkeeping support only. It is not tax advice or legal advice. Questions about what to file belong with a CPA or another qualified professional.
`,b=`# Backups and restore

Your books live on this PC. That's the good news (nobody else holds them) and the reason you need backups (if this PC breaks, so do your books). A backup is a copy you make on purpose, and it's the thing that saves you on a bad day.

## Where backups go

Open **Settings**, then the **Backups** tab. Under **Where backups go**, pick a folder. Choose a folder somewhere other than your books' own folder. TrueBalance won't let a backup be saved inside its own data folder.

## Make a backup

Press the backup button on the **Backups** tab. Your books need to be unlocked for this.

Each backup is one sealed file. It holds a consistent copy of your books, the key files they need, and every document you've stored. TrueBalance checks the file right after it writes it.

## Set a reminder

The **Backups** tab can remind you on a schedule. You can snooze it until tomorrow, or export the reminder as a calendar file so it shows up in the calendar you already use.

## What you need to open a backup

A backup opens with the passphrase your books had on the day you made it, or with the recovery code from that day. A newer passphrase won't open an older backup on its own.

If you changed your recovery code after making the backup, the newer code may not open it. Keep the code you had on the day the backup was made.

## Restoring

Restoring replaces what's in your books with the backup. Before you press restore, TrueBalance compares the backup with your books and lists what the restore would remove: entries, documents, mileage trips, expenses and vendors added after the backup. You can download a CSV list of the removed entries.

If this PC already has books, TrueBalance first saves a **safety copy** of them as they are now, on this computer. If the safety copy can't be saved, nothing is changed. The safety copy lives on the same PC, so it won't help if that PC is lost or broken. The change history written after the backup is kept in your books.

Read the warning in the restore screen carefully. If you have given reports to your preparer for those periods, they may no longer match your books. Restore only when you're sure.

After a restore, your books are restored and locked. Open them with the same passphrase or recovery code, then make a new recovery code.

## A simple rhythm

- Back up once a week, and before you close the year.
- Keep at least one copy on a different drive or in a different place from this PC.
- Keep the passphrase or recovery code that matches each backup. Don't test a backup by restoring it: a restore replaces your books.
`,g=`# Forgot your passphrase?

Deep breath. If you have your recovery code, this is a five-minute fix. If you don't, the books can't be recovered, and nobody can reset them for you. That's the trade-off that keeps your books private.

## Reset with your recovery code

1. On the lock screen, choose **Forgot it? Use your recovery code**.
2. Type the recovery code you wrote down. Capital letters, dashes and spaces don't matter, so type it the way it reads on paper.
3. Choose a new passphrase and press **Reset passphrase**.

Your books open, and your files stay as they are. Nothing is lost.

## The code works once

After you use a recovery code, it's switched off. Make a new one right away: go to **Lock and privacy**, then **Recovery code**, and press **Make a recovery code**. It asks for your current passphrase, so someone who walks past your unlocked computer can't make one for themselves.

Making a new code also switches off the old one, so only the newest code works.

## Changing your passphrase

Changing your passphrase keeps your recovery code. You don't need a new code just because you changed the passphrase. If someone else may have seen your code, though, make a new one.

## If you have neither

If you've lost the passphrase **and** the recovery code, the books are gone. There's no back door and no reset button for us to press. This is deliberate: it's what keeps your books yours.

So make the code today, while everything still opens.

## One honest limit

A new passphrase or a new code doesn't change the key that actually locks your files. If someone kept an old copy of the vault file, plus the passphrase or code that opened that copy, they could still get in. If you think that might have happened, make a new code, and keep old copies of your files somewhere only you can reach.
`,v=`# Moving to a new PC

Getting a new computer should feel like moving house, not like losing the house. Here's the order to do things in.

1. **On the old PC, make a backup.** Use the **Backups** tab in Settings and press the backup button.
2. **Copy the backup file yourself** to the new PC, on a USB drive or in a folder you choose. TrueBalance never uploads it anywhere.
3. **On the new PC, install TrueBalance** and check the download with the "Check your download" article.
4. **Restore before you set a passphrase.** On the first screen, under **Moving from another computer?**, press **Restore from a backup**. Type or paste the full path to your backup file, then type the passphrase your books had on the day of the backup, or that day's recovery code.
5. **Open the restored books** with the same passphrase or recovery code.
6. **Make a new recovery code** under **Lock and privacy**. The restored books use the code from the backup day, so a fresh one saves you from hunting for an old note.

Keep the old PC's copy until you've opened the books on the new PC and checked a few numbers you know by heart.

Already set a passphrase on the new PC? Restore from **Settings**, then the **Backups** tab, instead.

If the old PC is already lost or broken, you need a backup file you made earlier. Without one, those books can't be brought back.
`,T=`# Check your download

TrueBalance is free and open source, and its exe is not code-signed yet. Windows is cautious about files like that, so you may see a SmartScreen warning the first time you run it. That's expected. A checksum is a quick way to confirm the file you have is the file that was published.

## 1. Find the checksum on the release page

On the release page for the version you want, open the file named **SHA256SUMS**. It has one line for **TrueBalance.exe** and one for **TrueBalance.zip**. Each line is a long string of letters and numbers, two spaces, then the file name.

A release stays a draft until the owner publishes it. Check that it's published before you download.

## 2. Hash the file you downloaded

Open PowerShell in the folder that holds your download and run:

\`\`\`
Get-FileHash TrueBalance.exe -Algorithm SHA256
\`\`\`

It prints a long string called the hash.

## 3. Compare the two

PowerShell prints capital letters and SHA256SUMS uses small ones, so compare them ignoring case. If they match, your file is the one that SHA256SUMS describes, and it arrived undamaged.

A match doesn't prove who built the file, and it doesn't prove the release wasn't swapped. It only proves your copy matches the list. Check the release page itself for anything that looks wrong.
`,P=`# What TrueBalance never does

Trust is easier to give when someone tells you exactly what they don't do. So here's the list, and where it stops.

## It never sends your books anywhere

- **No internet.** The app's own server listens only on your PC, at 127.0.0.1, and only TrueBalance's own screens can talk to it.
- **No telemetry, no update check, no account, no cloud sync.** Nothing phones home to report how you use it.
- **No AI on your data.** The program has no assistant, and no text you type leaves your PC.
- **Books stay in one folder** on your PC: \`%LOCALAPPDATA%\\TrueBalance\`. Nothing is written next to the program itself.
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
`,x=`# Glossary

Plain words for the terms you'll see in the app.

**Backup**: a sealed copy of your books, the keys they need, and your stored documents, saved as one file in a folder you pick.

**Books**: everything TrueBalance keeps for you: the ledger, your papers, your settings. They live in one encrypted file on your PC.

**CPA packet**: the bundle of 12 reports a CPA or preparer can use. It holds no raw personal details.

**Data key**: the random key that actually locks your files. Your passphrase and your recovery code each lock that key, so either one can open your books.

**Balanced entry**: a posting whose debits and credits are equal. TrueBalance won't post an entry that doesn't balance.

**Lock**: closes the books until the passphrase is typed again. Locking a month or a year is different: that stops new posts to that period.

**Paper**: any file you drop into the Paper inbox: a statement, a receipt, a scan.

**Paper inbox**: where your papers wait before they're sorted and posted.

**Passphrase**: the password that opens your books.

**Post**: put a line into the books. Posting is the step that counts.

**Reconcile**: check an account's posted lines against the statement's balance, until the difference is $0.00.

**Recovery code**: a spare key, eight groups of four characters, shown once. It opens the books if you forget the passphrase, and it works once.

**Restore**: replace your books with a backup. TrueBalance saves a safety copy of your current books first.

**Safety copy**: the copy of your books that TrueBalance saves before a restore, so a mistake can be undone.

**Sort and post**: where you go through matched and unmatched lines and post them into the books.

**Template**: a saved picture of how a kind of paper is laid out, so next month's file is faster to read.

**Vault**: the encrypted place where your stored documents live, locked under your passphrase.
`,c=Object.assign({"../../../../OfflineCPA/frontend/src/features/help/content/01-getting-started.md":k,"../../../../OfflineCPA/frontend/src/features/help/content/02-your-daily-flow.md":w,"../../../../OfflineCPA/frontend/src/features/help/content/03-year-end-and-cpa-packet.md":m,"../../../../OfflineCPA/frontend/src/features/help/content/04-backups-and-restore.md":b,"../../../../OfflineCPA/frontend/src/features/help/content/05-forgot-your-passphrase.md":g,"../../../../OfflineCPA/frontend/src/features/help/content/06-moving-to-a-new-pc.md":v,"../../../../OfflineCPA/frontend/src/features/help/content/07-check-your-download.md":T,"../../../../OfflineCPA/frontend/src/features/help/content/08-what-truebalance-never-does.md":P,"../../../../OfflineCPA/frontend/src/features/help/content/09-glossary.md":x}),d=Object.keys(c).sort().map(n=>{const[t,...e]=c[n].replace(/\r\n/g,`
`).split(`
`);return{id:n.replace(/^.*\/\d*-?|\.md$/g,""),title:t.replace(/^# /,""),body:e}});function i(n){return n.split(/(\*\*[^*]+\*\*|`[^`]+`|\[[^\]]+\]\([^)]+\))/).map((t,e)=>{if(t.startsWith("**"))return o.jsx("strong",{children:i(t.slice(2,-2))},e);if(t.startsWith("`"))return o.jsx("code",{children:t.slice(1,-1)},e);const a=/^\[([^\]]+)\]\(([^)]+)\)$/.exec(t);return a?o.jsx("a",{href:a[2],children:a[1]},e):t})}function C(n){const t=[];for(let e=0;e<n.length;e++){const a=n[e],r=/^(- |\d+\. )/.exec(a)?.[1];if(a.startsWith("```")){const s=[];for(;++e<n.length&&!n[e].startsWith("```");)s.push(n[e]);t.push(o.jsx("pre",{children:s.join(`
`)},e))}else if(r){const s=r==="- "?/^- /:/^\d+\. /,h=[];for(;e<n.length&&s.test(n[e]);e++)h.push(o.jsx("li",{children:i(n[e].replace(s,""))},e));e--,t.push(r==="- "?o.jsx("ul",{children:h},e):o.jsx("ol",{start:parseInt(r,10),children:h},e))}else a.startsWith("## ")?t.push(o.jsx("h3",{children:i(a.slice(3))},e)):a.trim()&&t.push(o.jsx("p",{children:i(a)},e))}return t}function B(){return o.jsxs(o.Fragment,{children:[o.jsx(p,{active:"Help"}),o.jsxs("main",{className:"main help",children:[o.jsx("section",{className:"masthead",children:o.jsx("h1",{className:"masthead__title",children:"Help"})}),o.jsx("p",{className:"sub",children:"The same articles the app ships with."}),o.jsx("nav",{className:"help__toc","aria-label":"Articles",children:d.map(n=>o.jsx("a",{href:`#${n.id}`,children:n.title},n.id))}),d.map(n=>o.jsxs("article",{id:n.id,className:"help__article",children:[o.jsx("h2",{children:n.title}),C(n.body)]},n.id))]}),o.jsx(u,{})]})}const l=document.getElementById("root");if(!l)throw new Error("no root element");y.createRoot(l).render(o.jsx(f,{children:o.jsx(B,{})}));
