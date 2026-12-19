import { ArrowUpRight, X } from "lucide-react";
import { useEffect, useRef } from "react";
import { Link } from "react-router-dom";
import type { MessageKey } from "@/shared/i18n/messages";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { TopologyGlyph } from "./TopologyIcons";
import type { TopologyKind, TopologyNodeData } from "./topologyTypes";
import "./TopologyInspector.css";

const KIND_KEY: Record<Exclude<TopologyKind, "more">, MessageKey> = {
  entry: "overview.topology.entry",
  gateway: "overview.topology.gateway",
  server: "overview.topology.server",
  app: "overview.topology.app",
};

export function TopologyInspector({ item, onClose }: { item: TopologyNodeData; onClose: () => void }) {
  const { t } = useI18n();
  const closeRef = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    closeRef.current?.focus();
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") onClose();
    };
    document.addEventListener("keydown", onKeyDown);
    return () => document.removeEventListener("keydown", onKeyDown);
  }, [onClose]);

  const kindKey = item.kind === "more" ? "overview.topology.more" : KIND_KEY[item.kind];

  return (
    <aside className="topo-inspector" data-tone={item.tone} aria-label={t("overview.topology.inspector")}>
      <header className="topo-inspector__head">
        <span className="topo-inspector__glyph" aria-hidden="true">
          <TopologyGlyph kind={item.kind} load={item.load} />
        </span>
        <div className="topo-inspector__title">
          <span className="topo-inspector__kind">{t(kindKey, { count: 0 })}</span>
          <h3 title={item.title}>{item.title}</h3>
        </div>
        <button
          ref={closeRef}
          type="button"
          className="topo-inspector__close"
          aria-label={t("overview.topology.closeInspector")}
          title={t("overview.topology.closeInspector")}
          onClick={onClose}
        >
          <X size={14} aria-hidden="true" />
        </button>
      </header>

      <p className="topo-inspector__subtitle" title={item.subtitle}>{item.subtitle}</p>

      <dl className="topo-inspector__details">
        {item.details.map((detail) => (
          <div key={detail.label}>
            <dt>{detail.label}</dt>
            <dd className={detail.mono ? "is-mono" : undefined}>{detail.value}</dd>
          </div>
        ))}
      </dl>

      {item.status ? (
        <section className="topo-inspector__split" aria-label={t("overview.topology.statusCodeSplit")}>
          <div className="topo-inspector__split-head">
            <span>{t("overview.topology.statusCodeSplit")}</span>
            <small>{t("overview.topology.statusCodeHint")}</small>
          </div>
          <div className="topo-inspector__bar" aria-hidden="true">
            {item.status
              .filter((slice) => slice.value > 0)
              .map((slice) => (
                <span key={slice.key} data-key={slice.key} style={{ flexGrow: slice.value }} />
              ))}
          </div>
          <dl className="topo-inspector__legend">
            {item.status.map((slice) => (
              <div key={slice.key}>
                <dt><i data-key={slice.key} aria-hidden="true" />{slice.label}</dt>
                <dd>{Math.round(slice.value).toLocaleString()}</dd>
              </div>
            ))}
          </dl>
        </section>
      ) : null}

      {item.links && item.links.length > 0 ? (
        <section className="topo-inspector__links" aria-label={t("overview.topology.related")}>
          <span className="topo-inspector__links-title">{t("overview.topology.related")}</span>
          <div className="topo-inspector__links-list">
            {item.links.map((link) => (
              <Link
                key={`${link.to}-${link.label}`}
                className="f-button f-button--quiet f-button--small"
                to={link.to}
              >
                {link.label}<ArrowUpRight size={14} aria-hidden="true" />
              </Link>
            ))}
          </div>
        </section>
      ) : null}

      {item.path ? (
        <div className="topo-inspector__foot">
          <Link className="f-button f-button--quiet f-button--small" to={item.path}>
            {t("overview.topology.openDetail")}<ArrowUpRight size={15} aria-hidden="true" />
          </Link>
          <small className="topo-inspector__hint">{t("overview.topology.doubleClickHint")}</small>
        </div>
      ) : null}
    </aside>
  );
}
