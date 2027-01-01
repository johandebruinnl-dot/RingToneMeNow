package com.ringtonemenow.captureprobe;

import android.content.*;
import android.database.*;
import android.net.Uri;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;
import java.io.*;

/** Read-only, temporary-grant sharing of completed WAVs; no path traversal or partial files. */
public final class CaptureProvider extends ContentProvider {
    public static final String AUTHORITY = "com.ringtonemenow.captureprobe.files";
    public static Uri uri(File file) { return new Uri.Builder().scheme("content").authority(AUTHORITY).appendPath(file.getName()).build(); }
    @Override public boolean onCreate() { return true; }
    private File file(Uri uri) throws FileNotFoundException {
        try {
            if (!AUTHORITY.equals(uri.getAuthority()) || uri.getPathSegments().size() != 1) throw new IOException("Invalid capture URI.");
            String name = uri.getLastPathSegment();
            if (name == null || !name.matches("capture-[A-Za-z0-9-]+\\.wav")) throw new IOException("Only completed capture WAVs can be shared.");
            File directory = CaptureStore.directory(getContext()).getCanonicalFile();
            File result = new File(directory, name).getCanonicalFile();
            if (!directory.equals(result.getParentFile()) || !result.isFile()) throw new IOException("Capture file was not found.");
            return result;
        } catch (IOException error) { throw new FileNotFoundException(error.getMessage()); }
    }
    @Override public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
        if (!"r".equals(mode)) throw new FileNotFoundException("Captures are shared read-only.");
        return ParcelFileDescriptor.open(file(uri), ParcelFileDescriptor.MODE_READ_ONLY);
    }
    @Override public String getType(Uri uri) { return "audio/wav"; }
    @Override public Cursor query(Uri uri, String[] projection, String selection, String[] args, String order) {
        try {
            File file = file(uri);
            String[] columns = projection == null ? new String[] { OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE } : projection;
            MatrixCursor cursor = new MatrixCursor(columns, 1); Object[] row = new Object[columns.length];
            for (int i = 0; i < columns.length; i++) {
                if (OpenableColumns.DISPLAY_NAME.equals(columns[i])) row[i] = file.getName();
                else if (OpenableColumns.SIZE.equals(columns[i])) row[i] = file.length();
            }
            cursor.addRow(row); return cursor;
        } catch (FileNotFoundException error) { return null; }
    }
    @Override public Uri insert(Uri uri, ContentValues values) { throw new UnsupportedOperationException("Read-only capture sharing."); }
    @Override public int update(Uri uri, ContentValues values, String where, String[] args) { throw new UnsupportedOperationException("Read-only capture sharing."); }
    @Override public int delete(Uri uri, String where, String[] args) { throw new UnsupportedOperationException("Read-only capture sharing."); }
}
