import "@fontsource-variable/geist";
import "@/theme/tokens.css";
import "@/theme/global.css";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { MemoryRouter } from "react-router-dom";
import { I18nProvider } from "@/shared/i18n/I18nProvider";
import { DesignPreview } from "./DesignPreview";

if (import.meta.env.DEV) {
  createRoot(document.getElementById("root")!).render(
    <StrictMode>
      <I18nProvider storageKey="cardo.preview.lang">
        <MemoryRouter>
          <DesignPreview />
        </MemoryRouter>
      </I18nProvider>
    </StrictMode>,
  );
}
