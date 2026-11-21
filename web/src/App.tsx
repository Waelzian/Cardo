import { Navigate, Route, Routes } from "react-router-dom";
import { AppShell } from "@/components/shell/AppShell";
import { NotFoundPage } from "@/pages/NotFoundPage";
import { UsersPage } from "@/pages/identity/UsersPage";
import { OverviewPage } from "@/pages/overview/OverviewPage";

export default function App() {
  return (
    <Routes>
      <Route element={<AppShell />}>
        <Route index element={<Navigate to="/identity/users" replace />} />
        <Route path="/overview" element={<OverviewPage />} />
        <Route path="/identity/users" element={<UsersPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  );
}
