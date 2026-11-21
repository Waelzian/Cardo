import { useEffect, useState } from "react";
import { Outlet } from "react-router-dom";
import { Rail } from "./Rail";
import { TopBar } from "./TopBar";
import "./AppShell.css";

export function AppShell() {
  const [collapsed, setCollapsed] = useState(false);

  useEffect(() => {
    const query = window.matchMedia("(max-width: 1180px)");
    const apply = () => setCollapsed(query.matches);
    apply();
    query.addEventListener("change", apply);
    return () => query.removeEventListener("change", apply);
  }, []);

  return (
    <div className={`shell${collapsed ? " is-collapsed" : ""}`}>
      <Rail collapsed={collapsed} onToggle={() => setCollapsed((value) => !value)} />
      <div className="shell-main">
        <TopBar />
        <main className="shell-content">
          <Outlet />
        </main>
      </div>
    </div>
  );
}
