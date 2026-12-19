package com.livingtours.livingbank;

import android.app.PendingIntent;
import android.appwidget.AppWidgetManager;
import android.appwidget.AppWidgetProvider;
import android.content.BroadcastReceiver;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.os.Build;
import android.widget.RemoteViews;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.text.DecimalFormat;
import java.text.DecimalFormatSymbols;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Arrays;
import java.util.Comparator;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.Locale;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/**
 * Widget de ecrã: saldo por conta e últimos movimentos.
 * Atualiza só ao toque (sem periodicidade). Usa a sessão guardada por LbNativePlugin.
 */
public class LivingBankWidget extends AppWidgetProvider {

    static final String ACTION_REFRESH = "com.livingtours.livingbank.WIDGET_REFRESH";
    private static final ExecutorService POOL = Executors.newSingleThreadExecutor();
    private static final int MAX_ACCOUNTS = 4;
    private static final int MAX_MOVEMENTS = 3;

    private static final DecimalFormat MONEY;
    static {
        DecimalFormatSymbols symbols = new DecimalFormatSymbols(Locale.US);
        symbols.setGroupingSeparator('\u00a0');
        MONEY = new DecimalFormat("#,##0.00", symbols);
    }

    @Override
    public void onReceive(Context ctx, Intent intent) {
        String action = intent.getAction();
        if (AppWidgetManager.ACTION_APPWIDGET_UPDATE.equals(action) || ACTION_REFRESH.equals(action)) {
            AppWidgetManager mgr = AppWidgetManager.getInstance(ctx);
            int[] ids = mgr.getAppWidgetIds(new ComponentName(ctx, LivingBankWidget.class));
            BroadcastReceiver.PendingResult pending = goAsync();
            POOL.execute(() -> {
                try {
                    for (int id : ids) render(ctx, mgr, id);
                } finally {
                    pending.finish();
                }
            });
        } else {
            super.onReceive(ctx, intent);
        }
    }

    /** Pede a todos os widgets para se redesenharem (chamado pela app quando a sessão muda). */
    static void refreshAll(Context ctx) {
        Intent intent = new Intent(ctx, LivingBankWidget.class).setAction(ACTION_REFRESH);
        ctx.sendBroadcast(intent);
    }

    private static void render(Context ctx, AppWidgetManager mgr, int widgetId) {
        RemoteViews views = new RemoteViews(ctx.getPackageName(), R.layout.livingbank_widget);

        Intent refresh = new Intent(ctx, LivingBankWidget.class).setAction(ACTION_REFRESH);
        int flags = PendingIntent.FLAG_UPDATE_CURRENT
                | (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M ? PendingIntent.FLAG_IMMUTABLE : 0);
        views.setOnClickPendingIntent(R.id.widget_root, PendingIntent.getBroadcast(ctx, widgetId, refresh, flags));

        try {
            SharedPreferences prefs = LbNativePlugin.widgetPrefs(ctx);
            String token = prefs.getString("token", null);
            String apiUrl = prefs.getString("apiUrl", null);
            if (token == null || apiUrl == null) {
                setStatus(views, "Inicia sessão na app");
                clearData(views);
            } else {
                loadData(views, token, apiUrl, selectedAccounts(prefs, widgetId));
            }
        } catch (SessionExpiredException e) {
            setStatus(views, "Sessão expirada: abre a app");
            clearData(views);
        } catch (Exception e) {
            setStatus(views, "Sem ligação. Toca para tentar de novo");
        }

        mgr.updateAppWidget(widgetId, views);
    }

    /** Contas escolhidas para este widget; null = todas as ativas. */
    private static Set<String> selectedAccounts(SharedPreferences prefs, int widgetId) {
        String raw = prefs.getString("accounts_" + widgetId, null);
        if (raw == null || raw.isEmpty()) return null;
        return new HashSet<>(Arrays.asList(raw.split(",")));
    }

    private static void loadData(RemoteViews views, String token, String apiUrl, Set<String> filter) throws Exception {
        JSONArray accounts = getJson(apiUrl + "/api/bank-accounts", token).getJSONArray("_list");
        List<JSONObject> active = new ArrayList<>();
        for (int i = 0; i < accounts.length(); i++) {
            JSONObject a = accounts.getJSONObject(i);
            if (!a.optBoolean("isActive", true)) continue;
            if (filter != null && !filter.contains(a.optString("id"))) continue;
            active.add(a);
        }

        int[] accountRows = {R.id.acc1, R.id.acc2, R.id.acc3, R.id.acc4};
        clearData(views);
        for (int i = 0; i < Math.min(active.size(), MAX_ACCOUNTS); i++) {
            JSONObject a = active.get(i);
            String name = a.optString("displayName", "Conta");
            String balance = a.isNull("latestBalance")
                    ? "—"
                    : MONEY.format(a.optDouble("latestBalance")) + " " + a.optString("currency", "");
            views.setTextViewText(accountRows[i], name + "   " + balance);
            views.setViewVisibility(accountRows[i], android.view.View.VISIBLE);
        }

        List<JSONObject> movements = new ArrayList<>();
        for (JSONObject a : active) {
            String id = a.getString("id");
            JSONArray items = getJson(apiUrl + "/api/bank-accounts/" + id + "/transactions?pageSize=" + MAX_MOVEMENTS, token)
                    .getJSONArray("_list");
            for (int i = 0; i < items.length(); i++) {
                movements.add(items.getJSONObject(i));
            }
        }
        Collections.sort(movements, new Comparator<JSONObject>() {
            @Override
            public int compare(JSONObject x, JSONObject y) {
                return y.optString("bookingDate").compareTo(x.optString("bookingDate"));
            }
        });

        int[] movementRows = {R.id.mov1, R.id.mov2, R.id.mov3};
        for (int i = 0; i < Math.min(movements.size(), MAX_MOVEMENTS); i++) {
            JSONObject m = movements.get(i);
            boolean debit = "DBIT".equals(m.optString("creditDebitIndicator"));
            String sign = debit ? "-" : "+";
            String line = m.optString("bookingDate") + "  " + m.optString("description", "")
                    + "  " + sign + MONEY.format(Math.abs(m.optDouble("amount"))) + " " + m.optString("currency", "");
            views.setTextViewText(movementRows[i], line);
            views.setViewVisibility(movementRows[i], android.view.View.VISIBLE);
        }

        String time = new java.text.SimpleDateFormat("HH:mm", Locale.getDefault()).format(new java.util.Date());
        setStatus(views, "Atualizado às " + time);
    }

    private static void clearData(RemoteViews views) {
        int[] rows = {R.id.acc1, R.id.acc2, R.id.acc3, R.id.acc4, R.id.mov1, R.id.mov2, R.id.mov3};
        for (int r : rows) views.setViewVisibility(r, android.view.View.GONE);
    }

    private static void setStatus(RemoteViews views, String text) {
        views.setTextViewText(R.id.status, text);
    }

    /** Pedido GET autenticado. Listas vêm como { "_list": [...] } para manter um único retorno. */
    static JSONObject getJson(String address, String token) throws Exception {
        HttpURLConnection conn = (HttpURLConnection) new URL(address).openConnection();
        conn.setConnectTimeout(10000);
        conn.setReadTimeout(15000);
        conn.setRequestProperty("Authorization", "Bearer " + token);
        conn.setRequestProperty("Accept", "application/json");
        try {
            int code = conn.getResponseCode();
            if (code == 401 || code == 403) throw new SessionExpiredException();
            if (code != 200) throw new Exception("HTTP " + code);
            StringBuilder sb = new StringBuilder();
            try (InputStream in = conn.getInputStream()) {
                byte[] buf = new byte[4096];
                int n;
                while ((n = in.read(buf)) > 0) sb.append(new String(buf, 0, n, "UTF-8"));
            }
            String body = sb.toString().trim();
            if (body.startsWith("[")) {
                return new JSONObject().put("_list", new JSONArray(body));
            }
            JSONObject obj = new JSONObject(body);
            if (obj.has("items")) {
                return new JSONObject().put("_list", obj.getJSONArray("items"));
            }
            return obj;
        } finally {
            conn.disconnect();
        }
    }

    static class SessionExpiredException extends Exception {
    }
}
