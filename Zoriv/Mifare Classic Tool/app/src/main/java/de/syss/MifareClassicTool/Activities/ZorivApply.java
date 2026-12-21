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

import android.app.Activity;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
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
import android.widget.TextView;
import android.widget.Toast;

import java.io.File;
import java.util.ArrayList;

import de.syss.MifareClassicTool.Common;
import de.syss.MifareClassicTool.MCReader;
import de.syss.MifareClassicTool.R;

/**
 * Zoriv (2026-12-18): a dedicated "Analizar" (Analyse) screen. It is strictly
 * <b>read-only</b>: the user picks a dump file (.mct) and the screen shows what
 * that dump contains (zone, remaining trips, trip records and the raw data). If
 * a MIFARE Classic tag is then held to the device, the tag is <b>read</b> (never
 * written) with the bundled SUMA keys and compared with the chosen file, so the
 * user can see whether the file and the card hold the same zone and trips.
 * <p>
 * This screen does not write anything to any card. Writing dumps to your own
 * blank cards is what the standard "Write tag" screen is for.
 * @author Zoriv
 */
public class ZorivApply extends BasicActivity {

    private static final String LOG_TAG = ZorivApply.class.getSimpleName();

    /** Title / profile signature of a zone AB card (sector 3, first block). */
    private static final String AB_TITLE = "C1F40060FF2D00000060FCDFBB050008";

    /** Name of the bundled SUMA key file inside the keys directory. */
    private static final String SUMA_KEY_FILE = "suma.keys";

    private static final int FC_CHOOSE_DUMP = 1;

    private static final String PREFS = "zoriv_analyze";
    private static final String PREF_LAST = "last_dump_path";

    private final Handler mHandler = new Handler(Looper.getMainLooper());
    private SharedPreferences mPrefs;
    private TextView mStatus;
    private TextView mFileName;
    private TextView mFileResult;
    private TextView mCardResult;
    private TextView mCompare;
    private TextView mRaw;
    private View mRawContainer;
    private Button mCopy;
    private Button mShare;

    private String mDumpPath;
    private boolean mFileLoaded = false;
    private int mFileRemaining = -1;
    private String mFileZone = "";
    private String mFileSummary = "";
    private String mSummary = "";
    private boolean mBusy = false;

    @Override
    public void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_zoriv_apply);
        // Keep the screen on while analysing / comparing cards.
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        mStatus = findViewById(R.id.textViewZorivApplyStatus);
        mFileName = findViewById(R.id.textViewZorivApplyFile);
        mFileResult = findViewById(R.id.textViewZorivApplyFileResult);
        mCardResult = findViewById(R.id.textViewZorivApplyCardResult);
        mCompare = findViewById(R.id.textViewZorivApplyCompare);
        mRaw = findViewById(R.id.textViewZorivApplyRaw);
        mRaw.setOnLongClickListener(v -> copyRaw());
        mRawContainer = findViewById(R.id.containerZorivApplyRaw);
        mCopy = findViewById(R.id.buttonZorivApplyCopy);
        mCopy.setOnClickListener(v -> copySummary());
        mShare = findViewById(R.id.buttonZorivApplyShare);
        mShare.setOnClickListener(v -> shareSummary());
        showVersion();
        mPrefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        if (savedInstanceState != null) {
            mDumpPath = savedInstanceState.getString("dump_path", null);
        }
        // Fall back to the last file analysed, so it is ready again on reopen.
        if (mDumpPath == null) {
            mDumpPath = mPrefs.getString(PREF_LAST, null);
        }
        if (mDumpPath != null && new File(mDumpPath).exists()) {
            analyseFile(new File(mDumpPath));
        }
    }

    @Override
    public void onSaveInstanceState(Bundle outState) {
        super.onSaveInstanceState(outState);
        if (mDumpPath != null) {
            outState.putString("dump_path", mDumpPath);
        }
    }

    /**
     * Open the file chooser so the user can pick the dump to analyse.
     * @param view The button that triggered the method.
     */
    public void onChooseDump(View view) {
        Intent intent = new Intent(this, FileChooser.class);
        intent.putExtra(FileChooser.EXTRA_DIR,
                Common.getFile(Common.DUMPS_DIR).getAbsolutePath());
        intent.putExtra(FileChooser.EXTRA_TITLE,
                getString(R.string.zoriv_apply_choose_title));
        intent.putExtra(FileChooser.EXTRA_CHOOSER_TEXT,
                getString(R.string.zoriv_apply_choose_text));
        intent.putExtra(FileChooser.EXTRA_BUTTON_TEXT,
                getString(R.string.zoriv_apply_choose_button));
        startActivityForResult(intent, FC_CHOOSE_DUMP);
    }

    /**
     * Open the "Número total" screen to read a live card.
     * @param view The button that triggered the method.
     */
    public void onOpenTotal(View view) {
        startActivity(new Intent(this, ZorivTotalTrips.class));
    }

    /**
     * Clear the screen: forget the chosen file and any card comparison.
     * @param view The button that triggered the method.
     */
    public void onClear(View view) {
        mDumpPath = null;
        mFileLoaded = false;
        mFileRemaining = -1;
        mFileZone = "";
        mFileSummary = "";
        mSummary = "";
        mPrefs.edit().remove(PREF_LAST).apply();
        mFileName.setText(R.string.zoriv_apply_no_file);
        mFileResult.setVisibility(View.GONE);
        mCardResult.setVisibility(View.GONE);
        mCompare.setVisibility(View.GONE);
        mRawContainer.setVisibility(View.GONE);
        mCopy.setEnabled(false);
        mShare.setEnabled(false);
        mStatus.setText(R.string.zoriv_apply_ready);
    }

    @Override
    public void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == FC_CHOOSE_DUMP && resultCode == Activity.RESULT_OK) {
            String path = data.getStringExtra(FileChooser.EXTRA_CHOSEN_FILE);
            if (path != null) {
                mPrefs.edit().putString(PREF_LAST, path).apply();
                analyseFile(new File(path));
            }
        }
    }

    /**
     * Read and analyse a dump file (read-only): show its zone, remaining trips,
     * trip records and raw data.
     * @param file The dump file to analyse.
     */
    private void analyseFile(File file) {
        String[] dump = Common.readFileLineByLine(file, false, this);
        SparseArray<String[]> parsed = parseDump(dump);
        if (parsed.size() == 0) {
            mFileLoaded = false;
            mDumpPath = null;
            mFileName.setText(file.getName());
            mFileResult.setVisibility(View.GONE);
            mRawContainer.setVisibility(View.GONE);
            mSummary = "";
            mCopy.setEnabled(false);
            mShare.setEnabled(false);
            mStatus.setText(R.string.zoriv_apply_invalid_dump);
            return;
        }
        mDumpPath = file.getAbsolutePath();
        mFileLoaded = true;
        mFileRemaining = remainingTrips(parsed);
        mFileZone = zoneLabel(parsed);
        int registered = countTripRecords(parsed);
        String trips = (mFileRemaining >= 0)
                ? String.valueOf(mFileRemaining) : "?";

        mFileName.setText(file.getName());
        mFileResult.setText(getString(R.string.zoriv_apply_file_title) + " · "
                + getString(R.string.zoriv_apply_result_line,
                mFileZone, trips, registered)
                + " · " + getString(R.string.zoriv_apply_sectors, parsed.size()));
        mFileResult.setVisibility(View.VISIBLE);
        mRaw.setText(buildRawReport(parsed));
        mRawContainer.setVisibility(View.VISIBLE);
        // A new file invalidates any earlier card comparison.
        mCardResult.setVisibility(View.GONE);
        mCompare.setVisibility(View.GONE);
        // If no balance could be found, warn the file is probably not SUMA.
        mStatus.setText(mFileRemaining >= 0
                ? R.string.zoriv_apply_waiting
                : R.string.zoriv_apply_not_suma);
        mFileSummary = "Zoriv · Análisis\n"
                + "Archivo: " + file.getName() + "\n"
                + "Zona: " + mFileZone + "\n"
                + "Viajes: " + trips + "\n"
                + "Registros: " + registered;
        mSummary = mFileSummary;
        mCopy.setEnabled(true);
        mShare.setEnabled(true);
    }

    /**
     * Copy the current analysis summary to the clipboard.
     */
    private void copySummary() {
        if (mSummary.isEmpty()) {
            return;
        }
        ClipboardManager cm =
                (ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE);
        if (cm != null) {
            cm.setPrimaryClip(ClipData.newPlainText("Zoriv", mSummary));
            Toast.makeText(this, R.string.zoriv_total_copied,
                    Toast.LENGTH_SHORT).show();
        }
    }

    /**
     * Copy the raw file data to the clipboard (long-press on the data panel).
     * @return true when something was copied.
     */
    private boolean copyRaw() {
        CharSequence raw = mRaw.getText();
        if (raw == null || raw.length() == 0) {
            return false;
        }
        ClipboardManager cm =
                (ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE);
        if (cm == null) {
            return false;
        }
        cm.setPrimaryClip(ClipData.newPlainText("Zoriv datos", raw));
        Toast.makeText(this, R.string.zoriv_total_copied,
                Toast.LENGTH_SHORT).show();
        return true;
    }

    /**
     * Share the current analysis summary through the Android share sheet.
     */
    private void shareSummary() {
        if (mSummary.isEmpty()) {
            return;
        }
        Intent send = new Intent(Intent.ACTION_SEND);
        send.setType("text/plain");
        send.putExtra(Intent.EXTRA_TEXT, mSummary);
        startActivity(Intent.createChooser(send,
                getString(R.string.zoriv_total_share)));
    }

    /**
     * A tag was delivered to this screen. Read it (never write) and compare it
     * with the chosen file.
     */
    @Override
    public void onNewIntent(Intent intent) {
        setIntent(intent);
        if (intent == null || !intent.hasExtra(NfcAdapter.EXTRA_TAG)) {
            return;
        }
        int typeCheck = Common.treatAsNewTag(intent, this);
        if (typeCheck == -1 || typeCheck == -2) {
            startActivity(new Intent(this, TagInfoTool.class));
            return;
        }
        if (mBusy) {
            return;
        }
        if (!mFileLoaded) {
            mStatus.setText(R.string.zoriv_apply_choose_first);
            return;
        }
        readCard();
    }

    /**
     * Read the card held to the device using only the bundled SUMA keys and
     * compare it with the chosen file. Read-only; nothing is written.
     */
    private void readCard() {
        final MCReader reader = Common.checkForTagAndCreateReader(this);
        if (reader == null) {
            return;
        }
        mBusy = true;
        mStatus.setText(R.string.zoriv_apply_reading_card);
        new Thread(() -> {
            try {
                File[] keyFiles = sumaKeyFiles();
                if (keyFiles == null || reader.setKeyFile(keyFiles, this) < 1) {
                    failCard(reader);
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
                    failCard(reader);
                    return;
                }
                SparseArray<String[]> rawDump =
                        reader.readAsMuchAsPossible(keyMap);
                reader.close();
                if (rawDump == null || rawDump.size() == 0) {
                    failCard(null);
                    return;
                }
                final int cardRemaining = remainingTrips(rawDump);
                final String cardZone = zoneLabel(rawDump);
                final String cardTrips = (cardRemaining >= 0)
                        ? String.valueOf(cardRemaining) : "?";
                final int cardSectors = rawDump.size();
                mHandler.post(() -> {
                    mBusy = false;
                    mCardResult.setText(
                            getString(R.string.zoriv_apply_card_title) + " · "
                            + getString(R.string.zoriv_apply_result_line_card,
                            cardZone, cardTrips)
                            + " · " + getString(
                            R.string.zoriv_apply_sectors, cardSectors));
                    mCardResult.setVisibility(View.VISIBLE);
                    boolean same = cardZone.equals(mFileZone)
                            && cardRemaining == mFileRemaining
                            && cardRemaining >= 0;
                    mCompare.setText(same
                            ? R.string.zoriv_apply_compare_same
                            : R.string.zoriv_apply_compare_diff);
                    mCompare.setTextColor(same ? 0xFF00ABA9 : 0xFFD80073);
                    mCompare.setVisibility(View.VISIBLE);
                    mSummary = mFileSummary
                            + "\nTarjeta → Zona: " + cardZone
                            + " · Viajes: " + cardTrips + "\n"
                            + getString(same
                            ? R.string.zoriv_apply_compare_same
                            : R.string.zoriv_apply_compare_diff);
                    mStatus.setText(R.string.zoriv_apply_waiting);
                    buzz();
                });
            } catch (Exception e) {
                Log.e(LOG_TAG, "Reading card for comparison failed", e);
                failCard(reader);
            }
        }).start();
    }

    /**
     * Show the app version in the footer (best effort).
     */
    private void showVersion() {
        TextView version = findViewById(R.id.textViewZorivApplyVersion);
        if (version == null) {
            return;
        }
        try {
            String name = getPackageManager()
                    .getPackageInfo(getPackageName(), 0).versionName;
            version.setText(getString(R.string.zoriv_total_version, name));
        } catch (Exception e) {
            version.setText("");
        }
    }

    /**
     * Short haptic feedback to confirm a successful card read.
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

    /** Report a failed card read on the UI thread. */
    private void failCard(MCReader reader) {
        if (reader != null) {
            reader.close();
        }
        mHandler.post(() -> {
            mBusy = false;
            mCardResult.setVisibility(View.GONE);
            mCompare.setVisibility(View.GONE);
            mStatus.setText(R.string.zoriv_apply_card_failed);
        });
    }

    /**
     * The key files to read with: only {@code suma.keys} when present (fast),
     * otherwise every key file in the keys directory as a fallback.
     * @return The key files, or null if there are none.
     */
    private File[] sumaKeyFiles() {
        File keysDir = Common.getFile(Common.KEYS_DIR);
        File suma = new File(keysDir, SUMA_KEY_FILE);
        if (suma.exists()) {
            return new File[]{suma};
        }
        File[] all = keysDir.listFiles();
        if (all == null || all.length == 0) {
            return null;
        }
        java.util.Arrays.sort(all);
        return all;
    }

    /**
     * Parse an MCT dump (lines of "+Sector: N" followed by block hex strings)
     * into a sector-indexed array of block strings.
     * @param dump The dump file read line by line, or null.
     * @return Sectors keyed by index (empty if the dump could not be parsed).
     */
    private SparseArray<String[]> parseDump(String[] dump) {
        SparseArray<String[]> out = new SparseArray<>();
        if (dump == null) {
            return out;
        }
        SparseArray<ArrayList<String>> tmp = new SparseArray<>();
        int sector = -1;
        for (String line : dump) {
            if (line == null) {
                continue;
            }
            if (line.startsWith("+")) {
                String[] p = line.split(": ");
                try {
                    sector = Integer.parseInt(p[p.length - 1].trim());
                } catch (NumberFormatException e) {
                    sector = -1;
                    continue;
                }
                tmp.put(sector, new ArrayList<>());
            } else if (sector >= 0) {
                ArrayList<String> blocks = tmp.get(sector);
                if (blocks != null) {
                    blocks.add(line.trim());
                }
            }
        }
        for (int i = 0; i < tmp.size(); i++) {
            out.put(tmp.keyAt(i), tmp.valueAt(i).toArray(new String[0]));
        }
        return out;
    }

    /**
     * Remaining trips: sector 1, contract block (2nd data block), byte 4.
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

    /** Best-effort zone label from the title block (sector 3, first block). */
    private String zoneLabel(SparseArray<String[]> rawDump) {
        String[] sector3 = rawDump.get(3);
        if (sector3 != null && sector3.length > 0 && sector3[0] != null) {
            if (sector3[0].toUpperCase().equals(AB_TITLE)) {
                return getString(R.string.zoriv_zone_ab);
            }
        }
        return getString(R.string.zoriv_zone_pending);
    }

    /** Count the SUMA trip records across every sector. */
    private int countTripRecords(SparseArray<String[]> rawDump) {
        int trips = 0;
        for (int s = 0; s < rawDump.size(); s++) {
            String[] blocks = rawDump.valueAt(s);
            if (blocks == null) {
                continue;
            }
            for (String block : blocks) {
                if (isTripRecord(block)) {
                    trips++;
                }
            }
        }
        return trips;
    }

    /** True when a block carries the SUMA trip-record signature. */
    private boolean isTripRecord(String block) {
        if (block == null || block.length() != 32
                || block.indexOf('-') != -1) {
            return false;
        }
        String b = block.toUpperCase();
        return b.regionMatches(2, "989E", 0, 4)
                && b.regionMatches(26, "08", 0, 2);
    }

    /** Build a readable hex report of every sector that holds data. */
    private String buildRawReport(SparseArray<String[]> rawDump) {
        StringBuilder sb = new StringBuilder();
        for (int s = 0; s < rawDump.size(); s++) {
            int sector = rawDump.keyAt(s);
            String[] blocks = rawDump.valueAt(s);
            if (blocks == null || !hasData(blocks)) {
                continue;
            }
            sb.append("Sector ").append(sector).append('\n');
            for (int b = 0; b < blocks.length - 1; b++) {
                String block = blocks[b];
                if (block == null) {
                    continue;
                }
                sb.append("  ").append(spaceHex(block)).append('\n');
            }
        }
        return sb.toString().trim();
    }

    /** True when at least one data block is readable and not all zeros. */
    private boolean hasData(String[] blocks) {
        for (int b = 0; b < blocks.length - 1; b++) {
            String block = blocks[b];
            if (block == null || block.indexOf('-') != -1) {
                continue;
            }
            if (!block.matches("0{32}")) {
                return true;
            }
        }
        return false;
    }

    /** Group a 32-character hex block into byte pairs separated by spaces. */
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
}
