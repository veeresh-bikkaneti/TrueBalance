# Check your download

TrueBalance is free and open source, and its exe is not code-signed yet. Windows is cautious about files like that, so you may see a SmartScreen warning the first time you run it. That's expected. A checksum is a quick way to confirm the file you have is the file that was published.

## 1. Find the checksum on the release page

On the release page for the version you want, open the file named **SHA256SUMS**. It has one line for **TrueBalance.exe** and one for **TrueBalance.zip**. Each line is a long string of letters and numbers, two spaces, then the file name.

A release stays a draft until the owner publishes it. Check that it's published before you download.

## 2. Hash the file you downloaded

Open PowerShell in the folder that holds your download and run:

```
Get-FileHash TrueBalance.exe -Algorithm SHA256
```

It prints a long string called the hash.

## 3. Compare the two

PowerShell prints capital letters and SHA256SUMS uses small ones, so compare them ignoring case. If they match, your file is the one that SHA256SUMS describes, and it arrived undamaged.

A match doesn't prove who built the file, and it doesn't prove the release wasn't swapped. It only proves your copy matches the list. Check the release page itself for anything that looks wrong.
