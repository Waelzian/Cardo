import "@fontsource-variable/geist";
import "@/shared/theme/tokens.css";
import "@/shared/theme/global.css";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { BrowserRouter } from "react-router-dom";
import App from "@/panel/App";
import { PanelSessionProvider, useSession } from "@/panel/hooks/panelSession";
import { ToastProvider } from "@/shared/components/ui/Toast";
import { StepUpProvider } from "@/shared/hooks/useStepUp";
import { I18nProvider } from "@/shared/i18n/I18nProvider";
import { initTheme } from "@/shared/theme/theme";

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: 1,
      refetchOnWindowFocus: false,
    },
  },
});

initTheme();

function PanelRoot() {
  const { user, refresh } = useSession();

  return (
    <StepUpProvider
      allowPasskey={false}
      identityCenterUrl={user?.idpIssuer}
      onVerified={() => { void refresh(); }}
    >
      <BrowserRouter>
        <App />
      </BrowserRouter>
    </StepUpProvider>
  );
}

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <I18nProvider>
        <ToastProvider>
          <PanelSessionProvider>
            <PanelRoot />
          </PanelSessionProvider>
        </ToastProvider>
      </I18nProvider>
    </QueryClientProvider>
  </StrictMode>,
);
