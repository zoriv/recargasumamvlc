# Zoriv

Zoriv is a modified version of **MIFARE Classic Tool (MCT)** by Gerhard
Klostermeier (https://github.com/ikarus23/MifareClassicTool), based on
version 4.3.1. Like the original, it is distributed under the
**GNU General Public License v3** (see `LICENSE.txt`). All original
copyright notices have been kept.

## Changes made on 2026-12-01

- App name changed to "Zoriv" in all languages (`app_name`, `title_activity_main`).
- Application ID changed to `com.zoriv.app` so it can be installed next to
  the original app. The Java package (`de.syss.MifareClassicTool`) is unchanged.
- Launcher icon replaced with the Zoriv wordmark (white on black) at every
  density, plus the adaptive icon.
- Black theme: always-dark AppCompat theme, black background, bars and
  `#1A1A1A` buttons, white accent.
- Main screen restyled: Zoriv wordmark centred in the top bar
  (`MainMenu.java`), dark rounded cards with a thin border
  (`drawable/zoriv_card.xml`) and new original white icons
  (`drawable-xxhdpi/zoriv_ic_*.png`).
- "Help & Info" button removed from the main screen. The licence and
  credits are still available from the menu (⋮ → About).
- versionName changed to `1.0-zoriv (MCT 4.3.1)`.

- New "Auto read" section (new main-menu tile). It opens a new, self-contained
  screen (`ZorivAutoRead`): while it is open, every MIFARE Classic tag held to
  the phone is read with all key files in the keys directory and saved straight
  to `dump-files/` as `UID_<uid>_<date>.mct`, and it stays open so several tags
  can be saved in a row. New files only: `ZorivAutoRead.java`,
  `activity_zoriv_auto_read.xml`, `drawable-xxhdpi/zoriv_ic_auto.png`; plus a
  new tile in `activity_main_menu.xml`, an `onShowZorivAutoRead` handler in
  `MainMenu.java`, a manifest `<activity>` entry, and added strings. The
  existing Read Tag flow and all settings are left unchanged.

## Changes made for SUMA / Metrovalencia (2026-12)

- New "Número total" section (`ZorivTotalTrips`): while open, a SUMA card
  held to the phone is read automatically (only the bundled `suma.keys`, so
  it is fast and needs no key-mapping screen) and the screen shows the
  remaining trips (big grey number, with singular/plural label), the zone
  (AB recognised), the number of registered trip records on its own line,
  and the raw SUMA blocks. If the balance cannot be found it says the card
  does not look like a SUMA card.
- New "Datos / Exportar" section (`ZorivExport`): reads the card and lets you
  share, copy or save (`.mct`) the full dump, with a header line showing the
  UID and sectors read and the date/time included in the exported text.
- "Read tag" gained a sector picker to open one specific sector after a read
  (the original "show everything" behaviour is kept as a neutral button).
- Both Zoriv screens keep the display on while reading a card.
- versionName changed to `1.2-zoriv (MCT 4.3.1)`.

New files only for the above: `ZorivTotalTrips.java`, `ZorivExport.java`,
`activity_zoriv_total_trips.xml`, `activity_zoriv_export.xml`, plus the
`suma.keys` file, new strings, new main-menu tiles with their handlers in
`MainMenu.java`, and manifest `<activity>` entries. These screens only read
cards; nothing recharges or writes to a SUMA card.

All functionality (reading, writing, cloning UID, editing dumps, key files,
tools) is unchanged. The "Help & Info" screen still credits the original
author, as the licence requires.

## Building the APK

1. Install Android Studio (https://developer.android.com/studio).
2. Open the `Mifare Classic Tool` folder in it.
3. Build → Build APK(s), or connect the phone and press Run.
