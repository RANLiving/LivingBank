package com.livingtours.livingbank;

import android.os.Bundle;
import android.view.WindowManager;

import com.getcapacitor.BridgeActivity;

public class MainActivity extends BridgeActivity {
    @Override
    public void onCreate(Bundle savedInstanceState) {
        registerPlugin(LbNativePlugin.class);
        super.onCreate(savedInstanceState);
        // Impede capturas de ecrã e pré-visualização nas apps recentes (dados bancários).
        getWindow().setFlags(WindowManager.LayoutParams.FLAG_SECURE, WindowManager.LayoutParams.FLAG_SECURE);
    }
}
