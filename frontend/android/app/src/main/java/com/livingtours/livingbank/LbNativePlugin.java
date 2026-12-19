package com.livingtours.livingbank;

import android.app.DownloadManager;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.SharedPreferences;
import android.database.Cursor;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.provider.Settings;

import androidx.core.content.ContextCompat;
import androidx.core.content.FileProvider;
import androidx.security.crypto.EncryptedSharedPreferences;
import androidx.security.crypto.MasterKey;

import com.getcapacitor.JSObject;
import com.getcapacitor.Plugin;
import com.getcapacitor.PluginCall;
import com.getcapacitor.PluginMethod;
import com.getcapacitor.annotation.CapacitorPlugin;

import java.io.File;

/**
 * Pontes nativas usadas pela web (src/api/native.ts):
 * - installUpdate: transfere o APK do VPS e abre o instalador do sistema.
 * - saveWidgetSession / clearWidgetSession: token guardado de forma cifrada para o widget.
 */
@CapacitorPlugin(name = "LbNative")
public class LbNativePlugin extends Plugin {

    static final String WIDGET_PREFS = "lb_widget_session";
    static final String APK_NAME = "livingbank-update.apk";

    private long downloadId = -1;
    private BroadcastReceiver completeReceiver;

    @PluginMethod
    public void installUpdate(PluginCall call) {
        String url = call.getString("url");
        if (url == null || url.isEmpty()) {
            call.reject("URL do APK em falta.");
            return;
        }
        Context ctx = getContext();

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O && !ctx.getPackageManager().canRequestPackageInstalls()) {
            Intent settings = new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                    Uri.parse("package:" + ctx.getPackageName()));
            settings.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            ctx.startActivity(settings);
            JSObject result = new JSObject();
            result.put("status", "permission-required");
            call.resolve(result);
            return;
        }

        File dir = ctx.getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS);
        if (dir == null) {
            call.reject("Armazenamento indisponível.");
            return;
        }
        File apk = new File(dir, APK_NAME);
        if (apk.exists()) apk.delete();

        DownloadManager dm = (DownloadManager) ctx.getSystemService(Context.DOWNLOAD_SERVICE);
        DownloadManager.Request request = new DownloadManager.Request(Uri.parse(url));
        request.setTitle("LivingBank");
        request.setDescription("A transferir atualização");
        request.setMimeType("application/vnd.android.package-archive");
        request.setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE_NOTIFY_COMPLETED);
        request.setDestinationInExternalFilesDir(ctx, Environment.DIRECTORY_DOWNLOADS, APK_NAME);

        downloadId = dm.enqueue(request);
        registerCompleteReceiver(ctx, dm);

        JSObject result = new JSObject();
        result.put("status", "downloading");
        call.resolve(result);
    }

    private void registerCompleteReceiver(Context ctx, DownloadManager dm) {
        if (completeReceiver != null) return;
        completeReceiver = new BroadcastReceiver() {
            @Override
            public void onReceive(Context c, Intent intent) {
                long id = intent.getLongExtra(DownloadManager.EXTRA_DOWNLOAD_ID, -1);
                if (id != downloadId) return;
                try {
                    c.unregisterReceiver(this);
                } catch (IllegalArgumentException ignored) {
                }
                completeReceiver = null;

                Cursor cursor = dm.query(new DownloadManager.Query().setFilterById(id));
                boolean ok = false;
                if (cursor != null && cursor.moveToFirst()) {
                    int status = cursor.getInt(cursor.getColumnIndexOrThrow(DownloadManager.COLUMN_STATUS));
                    ok = status == DownloadManager.STATUS_SUCCESSFUL;
                }
                if (cursor != null) cursor.close();
                if (!ok) return;

                File apk = new File(c.getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS), APK_NAME);
                Uri uri = FileProvider.getUriForFile(c, c.getPackageName() + ".fileprovider", apk);
                Intent install = new Intent(Intent.ACTION_VIEW);
                install.setDataAndType(uri, "application/vnd.android.package-archive");
                install.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_ACTIVITY_NEW_TASK);
                c.startActivity(install);
            }
        };
        ContextCompat.registerReceiver(ctx, completeReceiver,
                new IntentFilter(DownloadManager.ACTION_DOWNLOAD_COMPLETE),
                ContextCompat.RECEIVER_EXPORTED);
    }

    @PluginMethod
    public void saveWidgetSession(PluginCall call) {
        String token = call.getString("token");
        String apiUrl = call.getString("apiUrl");
        if (token == null || apiUrl == null) {
            call.reject("token ou apiUrl em falta.");
            return;
        }
        try {
            SharedPreferences prefs = widgetPrefs(getContext());
            prefs.edit().putString("token", token).putString("apiUrl", apiUrl).apply();
            LivingBankWidget.refreshAll(getContext());
            call.resolve();
        } catch (Exception e) {
            call.reject("Não foi possível guardar a sessão do widget.", e);
        }
    }

    @PluginMethod
    public void clearWidgetSession(PluginCall call) {
        try {
            widgetPrefs(getContext()).edit().clear().apply();
            LivingBankWidget.refreshAll(getContext());
            call.resolve();
        } catch (Exception e) {
            call.reject("Não foi possível limpar a sessão do widget.", e);
        }
    }

    /** Grava o ficheiro na cache e abre o menu de partilha do Android. */
    @PluginMethod
    public void shareFile(PluginCall call) {
        String name = call.getString("fileName");
        String base64 = call.getString("base64");
        String mimeType = call.getString("mimeType", "application/octet-stream");
        if (name == null || base64 == null) {
            call.reject("fileName ou base64 em falta.");
            return;
        }
        try {
            Context ctx = getContext();
            File dir = new File(ctx.getCacheDir(), "shared");
            if (!dir.exists() && !dir.mkdirs()) {
                call.reject("Não foi possível criar a pasta de partilha.");
                return;
            }
            String safeName = name.replaceAll("[^A-Za-z0-9._-]", "_");
            File file = new File(dir, safeName);
            byte[] data = android.util.Base64.decode(base64, android.util.Base64.DEFAULT);
            try (java.io.FileOutputStream out = new java.io.FileOutputStream(file)) {
                out.write(data);
            }

            Uri uri = FileProvider.getUriForFile(ctx, ctx.getPackageName() + ".fileprovider", file);
            Intent send = new Intent(Intent.ACTION_SEND);
            send.setType(mimeType);
            send.putExtra(Intent.EXTRA_STREAM, uri);
            send.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            getActivity().startActivity(Intent.createChooser(send, "Partilhar movimentos"));
            call.resolve();
        } catch (Exception e) {
            call.reject("Não foi possível partilhar o ficheiro.", e);
        }
    }

    /** Abre o menu de partilha com texto (ex.: resumo de saldos). */
    @PluginMethod
    public void shareText(PluginCall call) {
        String text = call.getString("text");
        String title = call.getString("title", "Partilhar");
        if (text == null) {
            call.reject("text em falta.");
            return;
        }
        Intent send = new Intent(Intent.ACTION_SEND);
        send.setType("text/plain");
        send.putExtra(Intent.EXTRA_TEXT, text);
        send.putExtra(Intent.EXTRA_TITLE, title);
        getActivity().startActivity(Intent.createChooser(send, title));
        call.resolve();
    }

    static SharedPreferences widgetPrefs(Context ctx) throws Exception {
        MasterKey key = new MasterKey.Builder(ctx).setKeyScheme(MasterKey.KeyScheme.AES256_GCM).build();
        return EncryptedSharedPreferences.create(
                ctx,
                WIDGET_PREFS,
                key,
                EncryptedSharedPreferences.PrefKeyEncryptionScheme.AES256_SIV,
                EncryptedSharedPreferences.PrefValueEncryptionScheme.AES256_GCM);
    }
}
