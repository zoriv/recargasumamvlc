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
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.res.AssetManager;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.util.Log;
import android.util.SparseArray;
import android.view.View;
import android.widget.Button;
import android.widget.TextView;
import android.widget.Toast;

import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.HashSet;

import de.syss.MifareClassicTool.Common;
import de.syss.MifareClassicTool.MCReader;
import de.syss.MifareClassicTool.R;

/**
 * Zoriv (2026-12-13): a dedicated "Aplicar" (Apply) screen. The user chooses a
 * dump file once (file picker) and it is remembered; one dump can also be
 * marked as the default, which is loaded automatically every time this screen
 * is opened. While the screen is open, any MIFARE Classic tag held to the
 * device is written with the selected dump automatically (writing every block
 * whose write key is known, skipping the manufacturer block and read-only
 * blocks, exactly like the regular "Write dump" flow does when it writes "as
 * much as possible"). The screen stays open so the same dump can be applied to
 * several tags in a row. This is a new, self-contained section; it does not
 * change the existing Write Tag flow or any setting.
 * @author Zoriv
 */
public class ZorivApply extends BasicActivity {

    private static final String LOG_TAG = ZorivApply.class.getSimpleName();

    private static final String PREFS = "zoriv_apply";
    private static final String PREF_CURRENT = "current_dump_path";
    private static final String PREF_DEFAULT = "default_dump_path";

    /** Dump bundled with the app, used as the factory default to apply. */
    private static final String BUNDLED_DUMP_NAME = "sumaab2_10.mct";

    private static final int FC_CHOOSE_DUMP = 1;

    private final Handler mHandler = new Handler(Looper.getMainLooper());
    private SharedPreferences mPrefs;
    private TextView mStatus;
    private TextView mFileName;
    private TextView mCounter;
    private Button mDefaultButton;
    private String mDumpPath;
    private int mAppliedCount = 0;
    private boolean mBusy = false;

    @Override
    public void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_zoriv_apply);
        mPrefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        mStatus = findViewById(R.id.textViewZorivApplyStatus);
        mFileName = findViewById(R.id.textViewZorivApplyFile);
        mCounter = findViewById(R.id.textViewZorivApplyCounter);
        mDefaultButton = findViewById(R.id.buttonZorivApplySetDefault);

        if (savedInstanceState != null) {
            mAppliedCount = savedInstanceState.getInt("applied_count", 0);
            mDumpPath = savedInstanceState.getString("dump_path", null);
        }

        // Pick up a remembered selection, or fall back to the default dump.
        if (mDumpPath == null) {
            mDumpPath = mPrefs.getString(PREF_CURRENT, null);
        }
        if (mDumpPath == null || !new File(mDumpPath).exists()) {
            mDumpPath = effectiveDefaultPath();
        }

        updateUi();
    }

    @Override
    public void onSaveInstanceState(Bundle outState) {
        super.onSaveInstanceState(outState);
        outState.putInt("applied_count", mAppliedCount);
        if (mDumpPath != null) {
            outState.putString("dump_path", mDumpPath);
        }
    }

    /**
     * Open the file chooser so the user can pick the dump to apply.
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
     * Mark the currently selected dump as the default (or clear the default if
     * it is already the default). The default is loaded automatically next time
     * this screen is opened.
     * @param view The button that triggered the method.
     */
    public void onSetDefault(View view) {
        if (mDumpPath == null) {
            Toast.makeText(this, R.string.zoriv_apply_choose_first,
                    Toast.LENGTH_LONG).show();
            return;
        }
        String def = mPrefs.getString(PREF_DEFAULT, null);
        if (mDumpPath.equals(def)) {
            // Toggle off: the current dump is already the default.
            mPrefs.edit().remove(PREF_DEFAULT).apply();
            Toast.makeText(this, R.string.zoriv_apply_default_cleared,
                    Toast.LENGTH_SHORT).show();
        } else {
            mPrefs.edit().putString(PREF_DEFAULT, mDumpPath).apply();
            Toast.makeText(this, R.string.zoriv_apply_default_set,
                    Toast.LENGTH_SHORT).show();
        }
        updateUi();
    }

    @Override
    public void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == FC_CHOOSE_DUMP && resultCode == Activity.RESULT_OK) {
            mDumpPath = data.getStringExtra(FileChooser.EXTRA_CHOSEN_FILE);
            // Remember the selection so it is still there next time.
            mPrefs.edit().putString(PREF_CURRENT, mDumpPath).apply();
            updateUi();
        }
    }

    /**
     * A tag was delivered to this screen. If it is a MIFARE Classic tag and a
     * dump is selected, write the dump to it; otherwise fall back to the tag
     * info tool (same behaviour as the other Zoriv screens).
     */
    @Override
    public void onNewIntent(Intent intent) {
        int typeCheck = Common.treatAsNewTag(intent, this);
        if (typeCheck == -1 || typeCheck == -2) {
            // Device or tag does not support MIFARE Classic.
            startActivity(new Intent(this, TagInfoTool.class));
            return;
        }
        if (mBusy) {
            // Still writing the previous tag.
            return;
        }
        if (mDumpPath == null) {
            mStatus.setText(R.string.zoriv_apply_choose_first);
            Toast.makeText(this, R.string.zoriv_apply_choose_first,
                    Toast.LENGTH_LONG).show();
            return;
        }
        applyDumpToTag();
    }

    /**
     * Read the selected dump and write every block whose write key is known to
     * the tag currently held to the device. Runs off the UI thread.
     */
    private void applyDumpToTag() {
        final MCReader reader = Common.checkForTagAndCreateReader(this);
        if (reader == null) {
            return;
        }
        mBusy = true;
        mStatus.setText(R.string.zoriv_apply_writing);

        final File dumpFile = new File(mDumpPath);
        new Thread(() -> {
            try {
                // 1. Read and validate the dump.
                String[] dump = Common.readFileLineByLine(dumpFile, false, this);
                if (dump == null || Common.isValidDump(dump, false) != 0) {
                    failInvalid(reader);
                    return;
                }

                // 2. Turn the flat dump into sector -> block -> bytes, and
                //    collect the keys stored in the dump itself.
                HashMap<Integer, HashMap<Integer, byte[]>> dumpWithPos =
                        new HashMap<>();
                HashSet<String> keysFromDump = new HashSet<>();
                int sector = 0;
                int block = 0;
                int maxSector = 0;
                for (int i = 0; i < dump.length; i++) {
                    if (dump[i].startsWith("+")) {
                        String[] tmp = dump[i].split(": ");
                        sector = Integer.parseInt(tmp[tmp.length - 1]);
                        block = 0;
                        maxSector = Math.max(maxSector, sector);
                        dumpWithPos.put(sector, new HashMap<>());
                    } else {
                        boolean isTrailer = (i + 1 == dump.length
                                || dump[i + 1].startsWith("+"));
                        if (isTrailer && dump[i].length() >= 32) {
                            String keyA = dump[i].substring(0, 12);
                            String keyB = dump[i].substring(20);
                            if (!keyA.contains("-")) {
                                keysFromDump.add(keyA);
                            }
                            if (!keyB.contains("-")) {
                                keysFromDump.add(keyB);
                            }
                        }
                        if (!dump[i].contains("-")) {
                            dumpWithPos.get(sector).put(block,
                                    Common.hex2Bytes(dump[i]));
                        }
                        block++;
                    }
                }
                if (dumpWithPos.isEmpty()) {
                    failInvalid(reader);
                    return;
                }

                // 3. Make sure the tag is big enough for the dump.
                if (reader.getSectorCount() - 1 < maxSector) {
                    fail(reader, R.string.zoriv_apply_tag_too_small);
                    return;
                }

                // 4. Build a key map from every key file plus the keys that
                //    were stored in the dump.
                File[] keyFiles = buildKeyFileList(keysFromDump);
                if (keyFiles == null || keyFiles.length == 0
                        || reader.setKeyFile(keyFiles, this) < 1) {
                    fail(reader, R.string.zoriv_apply_no_keys);
                    return;
                }
                reader.setMappingRange(0, maxSector);
                int status = -1;
                while (status < maxSector) {
                    status = reader.buildNextKeyMapPart();
                    if (status == -1) {
                        break;
                    }
                }
                SparseArray<byte[][]> keyMap = reader.getKeyMap();
                if (keyMap == null || keyMap.size() == 0) {
                    fail(reader, R.string.zoriv_apply_no_keys);
                    return;
                }

                // 5. Work out which blocks can actually be written.
                HashMap<Integer, int[]> dataPos =
                        new HashMap<>(dumpWithPos.size());
                for (int s : dumpWithPos.keySet()) {
                    HashMap<Integer, byte[]> blocks = dumpWithPos.get(s);
                    int[] blockNrs = new int[blocks.size()];
                    int j = 0;
                    for (int b : blocks.keySet()) {
                        blockNrs[j++] = b;
                    }
                    dataPos.put(s, blockNrs);
                }
                HashMap<Integer, HashMap<Integer, Integer>> writeOnPos =
                        reader.isWritableOnPositions(dataPos, keyMap);
                if (writeOnPos == null) {
                    fail(reader, R.string.zoriv_apply_write_failed);
                    return;
                }

                // 6. Write every safely-writable block (skip manufacturer
                //    block 0 and read-only / unknown-key blocks).
                int written = 0;
                int skipped = 0;
                for (int s : writeOnPos.keySet()) {
                    byte[][] keys = keyMap.get(s);
                    HashMap<Integer, Integer> blocks = writeOnPos.get(s);
                    if (keys == null || blocks == null) {
                        continue;
                    }
                    for (int b : blocks.keySet()) {
                        byte[] blockData = dumpWithPos.get(s) != null
                                ? dumpWithPos.get(s).get(b) : null;
                        if (blockData == null) {
                            continue;
                        }
                        // Never touch the manufacturer block.
                        if (s == 0 && b == 0) {
                            skipped++;
                            continue;
                        }
                        int wi = blocks.get(b);
                        byte[] writeKey = null;
                        boolean useAsKeyB = true;
                        if (wi == 1 || wi == 4) {
                            writeKey = keys[0];
                            useAsKeyB = false;
                        } else if (wi == 2 || wi == 5 || wi == 6) {
                            writeKey = keys[1];
                        } else if (wi == 3) {
                            if (keys[0] != null) {
                                writeKey = keys[0];
                                useAsKeyB = false;
                            } else {
                                writeKey = keys[1];
                            }
                        }
                        if (writeKey == null) {
                            skipped++;
                            continue;
                        }
                        // Retry once: consecutive writes sometimes fail.
                        int result = -1;
                        for (int k = 0; k < 2; k++) {
                            result = reader.writeBlock(
                                    s, b, blockData, writeKey, useAsKeyB);
                            if (result == 0) {
                                break;
                            }
                        }
                        if (result == 0) {
                            written++;
                        } else {
                            skipped++;
                        }
                    }
                }
                reader.close();

                final int writtenF = written;
                final int skippedF = skipped;
                mHandler.post(() -> {
                    mBusy = false;
                    if (writtenF > 0) {
                        mAppliedCount++;
                        updateCounter();
                        String msg = (skippedF == 0)
                                ? getString(R.string.zoriv_apply_done, writtenF)
                                : getString(R.string.zoriv_apply_done_partial,
                                        writtenF, skippedF);
                        mStatus.setText(msg);
                        Toast.makeText(this, msg, Toast.LENGTH_SHORT).show();
                    } else {
                        mStatus.setText(R.string.zoriv_apply_write_failed);
                        Toast.makeText(this, R.string.zoriv_apply_write_failed,
                                Toast.LENGTH_LONG).show();
                    }
                });
            } catch (Exception e) {
                Log.e(LOG_TAG, "Apply failed", e);
                fail(reader, R.string.zoriv_apply_write_failed);
            }
        }).start();
    }

    /**
     * Build the list of key files to use when mapping the tag: every file in
     * the keys directory, plus a temporary file holding the keys found in the
     * dump itself (so the dump's own keys are always tried).
     * @param keysFromDump Keys extracted from the dump's sector trailers.
     * @return The array of key files, or null if there are none.
     */
    private File[] buildKeyFileList(HashSet<String> keysFromDump) {
        ArrayList<File> files = new ArrayList<>();
        File keysDir = Common.getFile(Common.KEYS_DIR);
        File[] keyFiles = keysDir.listFiles();
        if (keyFiles != null) {
            Arrays.sort(keyFiles);
            for (File f : keyFiles) {
                if (f.isFile()) {
                    files.add(f);
                }
            }
        }
        if (!keysFromDump.isEmpty()) {
            File tmp = Common.getFile(
                    Common.TMP_DIR + "/zoriv_apply_dump.keys");
            if (Common.saveFile(tmp,
                    keysFromDump.toArray(new String[0]), false)) {
                files.add(tmp);
            }
        }
        return files.toArray(new File[0]);
    }

    /**
     * The dump that should be applied by default: the one the user marked as
     * default, or, if none, the dump bundled with the app
     * ({@link #BUNDLED_DUMP_NAME}).
     * @return The absolute path of the default dump, or null if none is
     * available.
     */
    private String effectiveDefaultPath() {
        String def = mPrefs.getString(PREF_DEFAULT, null);
        if (def != null && new File(def).exists()) {
            return def;
        }
        return ensureBundledDefault();
    }

    /**
     * Make sure the bundled default dump has been copied from the app assets
     * into the dump-files directory, and return its path.
     * @return The absolute path of the bundled dump, or null if it could not
     * be made available.
     */
    private String ensureBundledDefault() {
        File dest = Common.getFile(Common.DUMPS_DIR + "/" + BUNDLED_DUMP_NAME);
        if (!dest.exists()) {
            AssetManager assetManager = getAssets();
            try {
                InputStream in = assetManager.open(
                        Common.DUMPS_DIR + "/" + BUNDLED_DUMP_NAME);
                OutputStream out = new FileOutputStream(dest);
                Common.copyFile(in, out);
                in.close();
                out.flush();
                out.close();
            } catch (Exception e) {
                Log.e(LOG_TAG, "Could not copy bundled default dump", e);
                return null;
            }
        }
        return dest.exists() ? dest.getAbsolutePath() : null;
    }

    private void failInvalid(MCReader reader) {
        fail(reader, R.string.zoriv_apply_invalid_dump);
    }

    private void fail(MCReader reader, final int messageRes) {
        if (reader != null) {
            reader.close();
        }
        mHandler.post(() -> {
            mBusy = false;
            mStatus.setText(messageRes);
            Toast.makeText(this, messageRes, Toast.LENGTH_LONG).show();
        });
    }

    private void updateUi() {
        if (mDumpPath != null) {
            mFileName.setText(new File(mDumpPath).getName());
            // Is this the dump currently applied by default (user default, or
            // the bundled one when the user has set none)?
            boolean isDefault = mDumpPath.equals(effectiveDefaultPath());
            // Does the user have this one explicitly pinned as their default?
            boolean isUserDefault =
                    mDumpPath.equals(mPrefs.getString(PREF_DEFAULT, null));
            mStatus.setText(isDefault
                    ? R.string.zoriv_apply_waiting_default
                    : R.string.zoriv_apply_waiting);
            mDefaultButton.setEnabled(true);
            mDefaultButton.setText(isUserDefault
                    ? R.string.zoriv_apply_unset_default
                    : R.string.zoriv_apply_set_default);
        } else {
            mFileName.setText(R.string.zoriv_apply_no_file);
            mStatus.setText(R.string.zoriv_apply_choose_first);
            mDefaultButton.setText(R.string.zoriv_apply_set_default);
        }
        updateCounter();
    }

    private void updateCounter() {
        mCounter.setText(getString(R.string.zoriv_apply_count, mAppliedCount));
    }
}
