/*
 * Copyright 2026 Zoriv (fork of MIFARE Classic Tool by Gerhard Klostermeier)
 *
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <http://www.gnu.org/licenses/>.
 */

package de.syss.MifareClassicTool.Activities;

import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.Intent;
import android.nfc.NfcAdapter;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.VibrationEffect;
import android.os.Vibrator;
import android.util.Log;
import android.util.SparseArray;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.ProgressBar;
import android.widget.TextView;
import android.widget.Toast;

import java.io.File;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Date;
import java.util.Locale;

import de.syss.MifareClassicTool.Common;
import de.syss.MifareClassicTool.MCReader;
import de.syss.MifareClassicTool.R;

/**
 * Zoriv (2026-12-06): "Datos / Exportar" screen. While it is open, a card held
 * to the device is read automatically and its full dump is shown. The user can
 * then share or copy the raw data (useful for sending dumps of other zones so
 * the zone mapping can be completed).
 * <p>
 * Reading is automatic and robust: the tag is handled both in
 * {@link #onCreate(Bundle)} and {@link #onNewIntent(Intent)}, the activity is
 * {@code singleTop}, and it reads with the bundled {@code suma.keys} plus
 * {@code std.keys} (common defaults) so both SUMA and default sectors come out.
 * It does not change any other screen.
 * @author Zoriv
 */
public class ZorivExport extends BasicActivity {

    private static final String LOG_TAG = ZorivExport.class.getSimpleName();

    private final Handler mHandler = new Handler(Looper.getMainLooper());
    private TextView mStatus;
    private TextView mHeader;
    private TextView mDump;
    private ProgressBar mProgress;
    private Button mShare;
    private Button mCopy;
    private Button mSave;
    private String mDumpText = "";
    private String[] mMctLines = null;
    private String mUidStr = "unknown";
    private boolean mBusy = false;

    @Override
    public void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_zoriv_export);
        // Keep the screen on while reading cards.
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        mStatus = findViewById(R.id.textViewZorivExportStatus);
        mHeader = findViewById(R.id.textViewZorivExportHeader);
        mHeader.setOnLongClickListener(v -> copyHeader());
        mDump = findViewById(R.id.textViewZorivExportDump);
        mProgress = findViewById(R.id.progressZorivExport);
        mShare = findViewById(R.id.buttonZorivExportShare);
        mCopy = findViewById(R.id.buttonZorivExportCopy);
        mSave = findViewById(R.id.buttonZorivExportSave);
        mStatus.setText(R.string.zoriv_export_waiting);
        mShare.setEnabled(false);
        mCopy.setEnabled(false);
        mSave.setEnabled(false);
        mShare.setOnClickListener(v -> shareDump());
        mCopy.setOnClickListener(v -> copyDump());
        mSave.setOnClickListener(v -> saveDump());
        showVersion();
        handleTagIntent(getIntent());
    }

    @Override
    public void onNewIntent(Intent intent) {
        setIntent(intent);
        handleTagIntent(intent);
    }

    /**
     * Open the read-only "Analizar" screen to inspect a saved dump file.
     * @param view The button that triggered the method.
     */
    public void onOpenAnalyze(View view) {
        startActivity(new Intent(this, ZorivApply.class));
    }

    /**
     * Clear the screen back to the "hold a card" waiting state.
     * @param view The button that triggered the method.
     */
    public void onClear(View view) {
        mProgress.setVisibility(View.GONE);
        mHeader.setText("");
        mHeader.setVisibility(View.GONE);
        mDump.setText("");
        mDumpText = "";
        mMctLines = null;
        mUidStr = "unknown";
        mShare.setEnabled(false);
        mCopy.setEnabled(false);
        mSave.setEnabled(false);
        mStatus.setText(R.string.zoriv_export_waiting);
    }

    /**
     * If the intent carries an NFC tag, read it automatically.
     * @param intent The intent to inspect.
     */
    private void handleTagIntent(Intent intent) {
        if (intent == null || !intent.hasExtra(NfcAdapter.EXTRA_TAG)) {
            return;
        }
        int typeCheck = Common.treatAsNewTag(intent, this);
        if (typeCheck == -1 || typeCheck == -2) {
            startActivity(new Intent(this, TagInfoTool.class));
            return;
        }
        if (!mBusy) {
            readCard();
        }
    }

    /**
     * Read the card and build the full dump text.
     */
    private void readCard() {
        final MCReader reader = Common.checkForTagAndCreateReader(this);
        if (reader == null) {
            return;
        }
        mBusy = true;
        mProgress.setVisibility(View.VISIBLE);
        mStatus.setText(R.string.zoriv_export_reading);
        new Thread(() -> {
            try {
                File[] keyFiles = keyFiles();
                if (keyFiles == null || reader.setKeyFile(keyFiles, this) < 1) {
                    fail(reader);
                    return;
                }
                int lastSector = reader.getSectorCount() - 1;
                reader.setMappingRange(0, lastSector);
                int status = -1;
                while (status < lastSector) {
                    status = reader.buildNextKeyMapPart();
                    if (status == -1) {
                        break;
                    }
                }
                SparseArray<byte[][]> keyMap = reader.getKeyMap();
                if (keyMap == null || keyMap.size() == 0) {
                    fail(reader);
                    return;
                }
                SparseArray<String[]> rawDump =
                        reader.readAsMuchAsPossible(keyMap);
                byte[] uid = Common.getUID();
                reader.close();
                if (rawDump == null || rawDump.size() == 0) {
                    fail(null);
                    return;
                }
                final String text = buildDump(rawDump, uid, lastSector);
                final String[] mct = buildMct(rawDump, lastSector);
                final String uidStr = (uid != null)
                        ? Common.bytes2Hex(uid).toUpperCase() : "unknown";
                final int sectorsRead = rawDump.size();
                final int remaining = remainingTrips(rawDump);
                final String readTime = new SimpleDateFormat(
                        "yyyy-MM-dd HH:mm", Locale.US).format(new Date());
                mHandler.post(() -> {
                    mBusy = false;
                    mProgress.setVisibility(View.GONE);
                    mDumpText = text;
                    mMctLines = mct;
                    mUidStr = uidStr;
                    String header = getString(R.string.zoriv_export_header,
                            uidStr, sectorsRead, readTime);
                    if (remaining >= 0) {
                        header += "\n" + getString(
                                R.string.zoriv_export_trips, remaining);
                    }
                    mHeader.setText(header);
                    mHeader.setVisibility(View.VISIBLE);
                    mDump.setText(text);
                    mShare.setEnabled(true);
                    mCopy.setEnabled(true);
                    mSave.setEnabled(true);
                    mStatus.setText(R.string.zoriv_export_done);
                    buzz();
                });
            } catch (Exception e) {
                Log.e(LOG_TAG, "Reading card failed", e);
                fail(reader);
            }
        }).start();
    }

    /**
     * The key files to read with: {@code suma.keys} and {@code std.keys} when
     * present, otherwise every key file in the keys directory.
     * @return The key files, or null if there are none.
     */
    private File[] keyFiles() {
        File keysDir = Common.getFile(Common.KEYS_DIR);
        java.util.ArrayList<File> picked = new java.util.ArrayList<>();
        File suma = new File(keysDir, "suma.keys");
        File std = new File(keysDir, "std.keys");
        if (suma.exists()) {
            picked.add(suma);
        }
        if (std.exists()) {
            picked.add(std);
        }
        if (!picked.isEmpty()) {
            return picked.toArray(new File[0]);
        }
        File[] all = keysDir.listFiles();
        if (all == null || all.length == 0) {
            return null;
        }
        java.util.Arrays.sort(all);
        return all;
    }

    /**
     * Build a readable full dump of the card.
     * @param rawDump Sectors read from the card, keyed by sector index.
     * @param uid The card UID, or null.
     * @param lastSector The last sector index.
     * @return The dump as text.
     */
    private String buildDump(SparseArray<String[]> rawDump, byte[] uid,
            int lastSector) {
        StringBuilder sb = new StringBuilder();
        sb.append("Zoriv - volcado SUMA\n");
        String appVersion = appVersion();
        if (appVersion != null) {
            sb.append("App: Zoriv ").append(appVersion).append('\n');
        }
        if (uid != null) {
            sb.append("UID: ").append(Common.bytes2Hex(uid).toUpperCase())
                    .append('\n');
        }
        String now = new SimpleDateFormat("yyyy-MM-dd HH:mm:ss", Locale.US)
                .format(new Date());
        sb.append("Fecha: ").append(now).append('\n');
        sb.append('\n');
        for (int sector = 0; sector <= lastSector; sector++) {
            String[] blocks = rawDump.get(sector);
            sb.append("Sector ").append(sector)
                    .append(sectorNote(sector, blocks)).append('\n');
            if (blocks == null) {
                sb.append("  (sin clave / no leído)\n");
                continue;
            }
            for (String block : blocks) {
                if (block == null) {
                    continue;
                }
                sb.append("  ").append(spaceHex(block)).append('\n');
            }
        }
        return sb.toString().trim();
    }

    /**
     * Remaining SUMA trips: sector 1, contract block (2nd data block),
     * byte index 4. Mirrors the logic used in the "Número total" screen.
     * @param rawDump Sectors read from the card, keyed by sector index.
     * @return The remaining trips, or -1 if it could not be read.
     */
    private int remainingTrips(SparseArray<String[]> rawDump) {
        String[] sector1 = rawDump.get(1);
        if (sector1 == null || sector1.length < 2) {
            return -1;
        }
        String contract = sector1[1];
        if (contract == null || contract.length() != 32
                || contract.indexOf('-') != -1) {
            return -1;
        }
        try {
            return Integer.parseInt(contract.substring(8, 10), 16);
        } catch (NumberFormatException e) {
            return -1;
        }
    }

    /**
     * Show the app version in the footer (best effort).
     */
    private void showVersion() {
        TextView version = findViewById(R.id.textViewZorivExportVersion);
        if (version == null) {
            return;
        }
        String name = appVersion();
        version.setText(name != null
                ? getString(R.string.zoriv_total_version, name) : "");
    }

    /**
     * The app version name, or null if it cannot be read.
     * @return The version name, or null.
     */
    private String appVersion() {
        try {
            return getPackageManager()
                    .getPackageInfo(getPackageName(), 0).versionName;
        } catch (Exception e) {
            return null;
        }
    }

    /**
     * A short human note about a known SUMA sector, e.g. " (saldo / contrato)".
     * Returns an empty string for sectors with no known meaning.
     * @param sector The sector index.
     * @param blocks The sector's blocks, or null if unreadable.
     * @return The note (with a leading space) or an empty string.
     */
    private String sectorNote(int sector, String[] blocks) {
        if (sector == 0) {
            return " (fabricante / UID)";
        }
        if (sector == 1) {
            return " (saldo / contrato)";
        }
        if (sector == 3) {
            return " (título / zona)";
        }
        if (blocks != null) {
            for (String block : blocks) {
                if (isTripRecordBlock(block)) {
                    return " (viajes)";
                }
            }
        }
        return "";
    }

    /**
     * True when a block carries the SUMA trip-record signature: bytes 1–2
     * {@code 98 9e} and byte 13 {@code 08}.
     * @param block Block as a 32-character hex string, or null.
     * @return Whether the block looks like a SUMA trip record.
     */
    private boolean isTripRecordBlock(String block) {
        if (block == null || block.length() != 32 || block.indexOf('-') != -1) {
            return false;
        }
        String b = block.toUpperCase();
        return b.regionMatches(2, "989E", 0, 4)
                && b.regionMatches(26, "08", 0, 2);
    }

    /**
     * Build the dump in MCT format ("+Sector: N" headers, raw block hex,
     * "*..." for unreadable sectors), ready to save as a .mct file.
     * @param rawDump Sectors read from the card, keyed by sector index.
     * @param lastSector The last sector index.
     * @return The dump lines.
     */
    private String[] buildMct(SparseArray<String[]> rawDump, int lastSector) {
        ArrayList<String> lines = new ArrayList<>();
        for (int sector = 0; sector <= lastSector; sector++) {
            lines.add("+Sector: " + sector);
            String[] blocks = rawDump.get(sector);
            if (blocks != null) {
                Collections.addAll(lines, blocks);
            } else {
                lines.add("*No keys found or dead sector");
            }
        }
        return lines.toArray(new String[0]);
    }

    /**
     * Save the dump as a .mct file in the dump-files directory.
     */
    private void saveDump() {
        if (mMctLines == null || mMctLines.length == 0) {
            Toast.makeText(this, R.string.zoriv_export_nothing,
                    Toast.LENGTH_SHORT).show();
            return;
        }
        String ts = new SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US)
                .format(new Date());
        String fileName = "SUMA_" + mUidStr + "_" + ts + ".mct";
        File dest = new File(Common.getFile(Common.DUMPS_DIR), fileName);
        boolean ok = Common.saveFile(dest, mMctLines, false);
        if (ok) {
            Toast.makeText(this, getString(R.string.zoriv_export_saved,
                    fileName), Toast.LENGTH_LONG).show();
        } else {
            Toast.makeText(this, R.string.zoriv_export_save_failed,
                    Toast.LENGTH_LONG).show();
        }
    }

    /**
     * Group a hex block into byte pairs separated by spaces.
     * @param block The hex block.
     * @return The spaced hex string.
     */
    private String spaceHex(String block) {
        StringBuilder sb = new StringBuilder();
        String b = block.toUpperCase();
        for (int i = 0; i < b.length(); i += 2) {
            if (i > 0) {
                sb.append(' ');
            }
            sb.append(b, i, Math.min(i + 2, b.length()));
        }
        return sb.toString();
    }

    /**
     * Short haptic feedback to confirm a successful read.
     */
    private void buzz() {
        try {
            Vibrator v = (Vibrator) getSystemService(Context.VIBRATOR_SERVICE);
            if (v == null || !v.hasVibrator()) {
                return;
            }
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                v.vibrate(VibrationEffect.createOneShot(
                        60, VibrationEffect.DEFAULT_AMPLITUDE));
            } else {
                v.vibrate(60);
            }
        } catch (Exception ignored) {
            // Vibration is optional; never let it break a read.
        }
    }

    /**
     * Share the dump text through the Android share sheet.
     */
    private void shareDump() {
        if (mDumpText.isEmpty()) {
            Toast.makeText(this, R.string.zoriv_export_nothing,
                    Toast.LENGTH_SHORT).show();
            return;
        }
        Intent send = new Intent(Intent.ACTION_SEND);
        send.setType("text/plain");
        send.putExtra(Intent.EXTRA_TEXT, mDumpText);
        startActivity(Intent.createChooser(send,
                getString(R.string.zoriv_export_share)));
    }

    /**
     * Copy the header (UID, sectors, trips) to the clipboard (long-press).
     * @return true when something was copied.
     */
    private boolean copyHeader() {
        CharSequence header = mHeader.getText();
        if (header == null || header.length() == 0) {
            return false;
        }
        ClipboardManager cm =
                (ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE);
        if (cm == null) {
            return false;
        }
        cm.setPrimaryClip(ClipData.newPlainText("Zoriv cabecera", header));
        Toast.makeText(this, R.string.zoriv_export_copied,
                Toast.LENGTH_SHORT).show();
        return true;
    }

    /**
     * Copy the dump text to the clipboard.
     */
    private void copyDump() {
        if (mDumpText.isEmpty()) {
            Toast.makeText(this, R.string.zoriv_export_nothing,
                    Toast.LENGTH_SHORT).show();
            return;
        }
        ClipboardManager cm =
                (ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE);
        if (cm != null) {
            cm.setPrimaryClip(ClipData.newPlainText("Zoriv dump", mDumpText));
            Toast.makeText(this, R.string.zoriv_export_copied,
                    Toast.LENGTH_SHORT).show();
        }
    }

    /**
     * Report a failed read on the UI thread and get ready for the next tag.
     * @param reader Reader to close, or null if already closed.
     */
    private void fail(MCReader reader) {
        if (reader != null) {
            reader.close();
        }
        mHandler.post(() -> {
            mBusy = false;
            mProgress.setVisibility(View.GONE);
            mHeader.setText("");
            mHeader.setVisibility(View.GONE);
            mStatus.setText(R.string.zoriv_export_failed);
        });
    }
}
