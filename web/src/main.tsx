import "@fontsource-variable/geist";
import "@/theme/tokens.css";
import "@/theme/global.css";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { BrowserRouter } from "react-router-dom";
import App from "@/App";
import { ToastProvider } from "@/components/ui/Toast";
import { SessionProvider } from "@/hooks/session";
import { StepUpProvider } from "@/hooks/useStepUp";
import { I18nProvider } from "@/i18n/I18nProvider";

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: 1,
      refetchOnWindowFocus: false,
    },
  },
});

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <I18nProvider>
        <ToastProvider>
          <SessionProvider>
            <StepUpProvider>
              <BrowserRouter>
                <App />
              </BrowserRouter>
            </StepUpProvider>
          </SessionProvider>
        </ToastProvider>
      </I18nProvider>
    </QueryClientProvider>
  </StrictMode>,
);
