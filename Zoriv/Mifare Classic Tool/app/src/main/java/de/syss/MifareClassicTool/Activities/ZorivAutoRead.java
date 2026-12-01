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

import android.content.Intent;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.util.Log;
import android.util.SparseArray;
import android.widget.TextView;
import android.widget.Toast;

import java.io.File;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.Date;
import java.util.Locale;

import de.syss.MifareClassicTool.Common;
import de.syss.MifareClassicTool.MCReader;
import de.syss.MifareClassicTool.R;

/**
 * Zoriv (2026-12-01): a dedicated "Auto read" screen. While it is open, any
 * MIFARE Classic tag held to the device is read with every key file in the
 * keys directory and saved straight to the dump-files directory, named after
 * the UID and the current time. The screen stays open so several tags can be
 * saved one after another. This is a new, self-contained section; it does not
 * change the existing Read Tag flow or any setting.
 * @author Zoriv
 */
public class ZorivAutoRead extends BasicActivity {

    private static final String LOG_TAG = ZorivAutoRead.class.getSimpleName();

    private final Handler mHandler = new Handler(Looper.getMainLooper());
    private TextView mStatus;
    private TextView mCounter;
    private int mSavedCount = 0;
    private boolean mBusy = false;

    @Override
    public void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_zoriv_auto_read);
        mStatus = findViewById(R.id.textViewZorivAutoStatus);
        mCounter = findViewById(R.id.textViewZorivAutoCounter);
        if (savedInstanceState != null) {
            mSavedCount = savedInstanceState.getInt("saved_count", 0);
        }
        mStatus.setText(R.string.zoriv_auto_waiting);
        updateCounter();
    }

    @Override
    public void onSaveInstanceState(Bundle outState) {
        super.onSaveInstanceState(outState);
        outState.putInt("saved_count", mSavedCount);
    }

    /**
     * A tag was delivered to this screen. If it is a MIFARE Classic tag, read
     * and save it; otherwise fall back to the base behaviour (tag info tool).
     */
    @Override
    public void onNewIntent(Intent intent) {
        int typeCheck = Common.treatAsNewTag(intent, this);
        if (typeCheck == -1 || typeCheck == -2) {
            // Device or tag does not support MIFARE Classic.
            Intent i = new Intent(this, TagInfoTool.class);
            startActivity(i);
            return;
        }
        if (mBusy) {
            // Still reading the previous tag.
            return;
        }
        autoReadAndSave();
    }

    /**
     * Read the current tag with every key file present and save the dump.
     * Runs off the UI thread; UI updates are posted back to the main thread.
     */
    private void autoReadAndSave() {
        final MCReader reader = Common.checkForTagAndCreateReader(this);
        if (reader == null) {
            return;
        }
        mBusy = true;
        mStatus.setText(R.string.zoriv_auto_reading);
        new Thread(() -> {
            try {
                File keysDir = Common.getFile(Common.KEYS_DIR);
                File[] keyFiles = keysDir.listFiles();
                if (keyFiles == null || keyFiles.length == 0) {
                    fail(reader);
                    return;
                }
                Arrays.sort(keyFiles);
                if (reader.setKeyFile(keyFiles, this) < 1) {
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

                ArrayList<String> tmpDump = new ArrayList<>();
                for (int i = 0; i <= lastSector; i++) {
                    tmpDump.add("+Sector: " + i);
                    String[] val = rawDump.get(i);
                    if (val != null) {
                        Collections.addAll(tmpDump, val);
                    } else {
                        tmpDump.add("*No keys found or dead sector");
                    }
                }
                String[] dump = tmpDump.toArray(new String[0]);

                String uidStr = (uid != null)
                        ? Common.bytes2Hex(uid) : "unknown";
                String ts = new SimpleDateFormat(
                        "yyyyMMdd_HHmmss", Locale.US).format(new Date());
                final String fileName = "UID_" + uidStr + "_" + ts + ".mct";
                File dest = new File(
                        Common.getFile(Common.DUMPS_DIR), fileName);
                final boolean ok = Common.saveFile(dest, dump, false);

                mHandler.post(() -> {
                    mBusy = false;
                    if (ok) {
                        mSavedCount++;
                        updateCounter();
                        mStatus.setText(getString(
                                R.string.zoriv_auto_saved, fileName));
                        Toast.makeText(this, getString(
                                R.string.zoriv_auto_saved, fileName),
                                Toast.LENGTH_SHORT).show();
                    } else {
                        mStatus.setText(R.string.zoriv_auto_read_failed);
                    }
                });
            } catch (Exception e) {
                Log.e(LOG_TAG, "Auto read failed", e);
                fail(reader);
            }
        }).start();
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
            mStatus.setText(R.string.zoriv_auto_read_failed);
            Toast.makeText(this, R.string.zoriv_auto_read_failed,
                    Toast.LENGTH_LONG).show();
        });
    }

    private void updateCounter() {
        mCounter.setText(getString(R.string.zoriv_auto_count, mSavedCount));
    }
}
