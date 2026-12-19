package com.livingtours.livingbank;

import android.app.Activity;
import android.appwidget.AppWidgetManager;
import android.content.Intent;
import android.content.SharedPreferences;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.widget.ArrayAdapter;
import android.widget.Button;
import android.widget.ListView;
import android.widget.TextView;
import android.widget.Toast;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/**
 * Configuração do widget ao adicioná-lo: escolher quais as contas a mostrar.
 * Sem escolha guardada, o widget mostra todas as contas ativas.
 */
public class WidgetConfigActivity extends Activity {

    private final ExecutorService pool = Executors.newSingleThreadExecutor();
    private final Handler main = new Handler(Looper.getMainLooper());
    private final List<String> accountIds = new ArrayList<>();
    private int widgetId = AppWidgetManager.INVALID_APPWIDGET_ID;
    private ListView list;
    private TextView message;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setResult(RESULT_CANCELED);
        setContentView(R.layout.activity_widget_config);

        Bundle extras = getIntent().getExtras();
        if (extras != null) {
            widgetId = extras.getInt(AppWidgetManager.EXTRA_APPWIDGET_ID, AppWidgetManager.INVALID_APPWIDGET_ID);
        }
        if (widgetId == AppWidgetManager.INVALID_APPWIDGET_ID) {
            finish();
            return;
        }

        list = findViewById(R.id.account_list);
        message = findViewById(R.id.config_message);
        Button save = findViewById(R.id.config_save);
        list.setChoiceMode(ListView.CHOICE_MODE_MULTIPLE);
        save.setOnClickListener(v -> save());

        loadAccounts();
    }

    private void loadAccounts() {
        message.setText("A carregar contas…");
        pool.execute(() -> {
            try {
                SharedPreferences prefs = LbNativePlugin.widgetPrefs(this);
                String token = prefs.getString("token", null);
                String apiUrl = prefs.getString("apiUrl", null);
                if (token == null || apiUrl == null) {
                    showError("Inicia sessão na app primeiro.");
                    return;
                }
                JSONArray accounts = LivingBankWidget.getJson(apiUrl + "/api/bank-accounts", token).getJSONArray("_list");
                List<String> names = new ArrayList<>();
                accountIds.clear();
                for (int i = 0; i < accounts.length(); i++) {
                    JSONObject a = accounts.getJSONObject(i);
                    if (!a.optBoolean("isActive", true)) continue;
                    accountIds.add(a.getString("id"));
                    names.add(a.optString("displayName", "Conta"));
                }
                main.post(() -> {
                    list.setAdapter(new ArrayAdapter<>(this,
                            android.R.layout.simple_list_item_multiple_choice, names));
                    message.setText(names.isEmpty() ? "Sem contas ativas." : "Escolhe as contas a mostrar.");
                });
            } catch (LivingBankWidget.SessionExpiredException e) {
                showError("Sessão expirada: abre a app.");
            } catch (Exception e) {
                showError("Sem ligação à API.");
            }
        });
    }

    private void save() {
        StringBuilder selected = new StringBuilder();
        for (int i = 0; i < accountIds.size(); i++) {
            if (list.isItemChecked(i)) {
                if (selected.length() > 0) selected.append(',');
                selected.append(accountIds.get(i));
            }
        }
        try {
            LbNativePlugin.widgetPrefs(this).edit()
                    .putString("accounts_" + widgetId, selected.toString())
                    .apply();
        } catch (Exception e) {
            Toast.makeText(this, "Não foi possível guardar.", Toast.LENGTH_SHORT).show();
            return;
        }
        LivingBankWidget.refreshAll(this);
        Intent result = new Intent();
        result.putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, widgetId);
        setResult(RESULT_OK, result);
        finish();
    }

    private void showError(String text) {
        main.post(() -> message.setText(text));
    }

    @Override
    protected void onDestroy() {
        pool.shutdownNow();
        super.onDestroy();
    }
}
