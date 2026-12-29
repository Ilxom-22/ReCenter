# Decisions

Newest first.

## 2026-12-29 [tech] Inno Setup, installed per user
Why: one file for any PC, with shortcuts and uninstall, and no administrator rights.
Rejected: the app installing itself (more code to maintain), MSIX (needs a signing certificate).

## 2026-12-27 [tech] PRD.md stays the product and design document
Why: it is accurate, and code comments and scenarios refer to its section and rule numbers. Keep those numbers.
Rejected: `docs/product.md` and `docs/design.md` (a second copy would drift).

## 2026-12-26 [design] A simple permission card on Android
Why: the owner found the first version's card better: one reason and one Allow button per permission.
Rejected: separate items for Autostart with the maker's steps, "I have done this" and "Keep these permissions" in the card (1.1 to 1.3). The maker pages moved to the settings.

## 2026-12-26 [arch] The phone maker's battery page, not only Android's exemption
Why: on the owner's vivo and Redmi phones Android's battery exemption turned itself off, and [another project's logs](https://github.com/handfulofluck-lab/osra/issues/1636) show Xiaomi's battery manager rewriting it. So Allow opens the maker's page (on Xiaomi always, elsewhere once the exemption was undone), and the app asks again only once the phone has really stopped it (Android 11 and later).
Rejected: asking whenever the exemption is missing (it would never stop asking).

## 2026-12-25 [tech] Keep the name EyeRest in code, app ID and data folder
Why: the apps were renamed to Recenter, and updates must keep history and permissions.
Rejected: renaming everything (the phone would treat it as a new app).

## 2026-12-24 [arch] Two native engines tested against shared scenario files
Why: Android cannot reuse the WPF code. The JSON scenarios keep both engines the same.

## 2026-12-24 [tech] C# and WPF for Windows
Why: the app runs all day and needs sleep events, keyboard blocking, a cover on every monitor and a tray icon.
Rejected: Electron (considerably more memory for a timer).

## 2026-12-24 [tech] Uncompressed exe and software rendering
Why: memory rose above the 150 MB target after a few breaks. Together these brought the peak down to about 90 MB. A compressed exe is smaller but uses far more memory.

## 2026-12-24 [arch] Sleep is detected from several signals
Why: with Modern Standby, suspend notifications are not dependable alone. Power events, lock events and gaps in the heartbeat are combined into one absence.
