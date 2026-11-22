import { Plus } from "lucide-react";
import type { UpstreamCluster } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { ConditionRows } from "./ConditionRows";
import {
  conditionRowIncomplete,
  emptyRule,
  type RouteFormState,
  type SplitRuleRow,
  type SplitTargetRow,
} from "./routeFormModel";

export function RouteTrafficSplitFields({
  state,
  patch,
  clusters,
  primaryClusters,
}: {
  state: RouteFormState;
  patch: (value: Partial<RouteFormState>) => void;
  clusters: UpstreamCluster[];
  primaryClusters: UpstreamCluster[];
}) {
  const { t } = useI18n();
  const fallbackClusterId = state.upstreamClusterId || primaryClusters[0]?.id || clusters[0]?.id || "";

  const updateRule = (index: number, next: SplitRuleRow) =>
    patch({
      splitRules: state.splitRules.map((rule, position) => (position === index ? next : rule)),
    });

  const updateTarget = (ruleIndex: number, targetIndex: number, next: SplitTargetRow) => {
    const rule = state.splitRules[ruleIndex];
    updateRule(ruleIndex, {
      ...rule,
      targets: rule.targets.map((target, position) =>
        position === targetIndex ? next : target,
      ),
    });
  };

  return (
    <>
      <h3 className="form-section">{t("gateway.routes.form.upstreamSection")}</h3>

      <div className="form-grid">
        <Field label={t("gateway.routes.form.upstream")} htmlFor="gateway-route-cluster">
          <div className="field">
            <select
              id="gateway-route-cluster"
              value={state.upstreamClusterId}
              onChange={(event) => patch({ upstreamClusterId: event.target.value })}
            >
              {primaryClusters.map((cluster) => (
                <option key={cluster.id} value={cluster.id}>
                  {cluster.name}
                </option>
              ))}
            </select>
          </div>
        </Field>
      </div>

      <Field
        className="split-field"
        label={t("gateway.routes.form.trafficSplit")}
        hint={t("gateway.routes.form.trafficSplitHint")}
      >
        <div className="line-editor">
          {state.splitRules.map((rule, ruleIndex) => {
            const weight = rule.targets.reduce((sum, target) => sum + (target.weight || 0), 0);
            const conditionsInvalid =
              rule.conditions.length === 0 || rule.conditions.some(conditionRowIncomplete);

            return (
              <fieldset className="plugin-block split-rule" key={ruleIndex}>
                <legend>
                  <span className="plugin-code">
                    {t("gateway.routes.form.splitRule")} {ruleIndex + 1}
                  </span>
                </legend>

                <ConditionRows
                  rows={rule.conditions}
                  onChange={(conditions) => updateRule(ruleIndex, { ...rule, conditions })}
                  ariaLabel={t("gateway.routes.form.splitConditions")}
                  addLabel={t("gateway.routes.form.addCondition")}
                />

                {conditionsInvalid ? (
                  <span className="hint">
                    {t("gateway.routes.form.conditionIncomplete")}
                  </span>
                ) : null}

                <div className="line-editor split-targets">
                  {rule.targets.map((target, targetIndex) => (
                    <div className="split-target" key={targetIndex}>
                      <div className="field">
                        <select
                          aria-label={t("gateway.routes.form.targetCluster")}
                          value={target.clusterId}
                          onChange={(event) =>
                            updateTarget(ruleIndex, targetIndex, {
                              ...target,
                              clusterId: event.target.value,
                            })
                          }
                        >
                          {clusters.map((cluster) => (
                            <option key={cluster.id} value={cluster.id}>
                              {cluster.name}
                            </option>
                          ))}
                        </select>
                      </div>
                      <div className="field field-weight">
                        <input
                          aria-label={t("gateway.routes.form.targetWeight")}
                          type="number"
                          min={0}
                          value={target.weight}
                          onChange={(event) =>
                            updateTarget(ruleIndex, targetIndex, {
                              ...target,
                              weight: Number(event.target.value) || 0,
                            })
                          }
                        />
                      </div>
                      <button
                        type="button"
                        className="btn btn-small btn-quiet"
                        aria-label={t("common.remove")}
                        disabled={rule.targets.length === 1}
                        onClick={() =>
                          updateRule(ruleIndex, {
                            ...rule,
                            targets: rule.targets.filter((_, position) => position !== targetIndex),
                          })
                        }
                      >
                        ×
                      </button>
                    </div>
                  ))}

                  <div className="split-foot">
                    <button
                      type="button"
                      className="btn btn-small"
                      onClick={() =>
                        updateRule(ruleIndex, {
                          ...rule,
                          targets: [
                            ...rule.targets,
                            { clusterId: fallbackClusterId, weight: 0 },
                          ],
                        })
                      }
                    >
                      <Plus size={12} strokeWidth={1.5} aria-hidden="true" />
                      {t("gateway.routes.form.addTarget")}
                    </button>
                    {weight <= 0 ? (
                      <span className="hint">{t("gateway.routes.form.weightHint")}</span>
                    ) : null}
                  </div>
                </div>

                <button
                  type="button"
                  className="btn btn-small btn-quiet"
                  onClick={() =>
                    patch({
                      splitRules: state.splitRules.filter((_, position) => position !== ruleIndex),
                    })
                  }
                >
                  {t("gateway.routes.form.removeRule")}
                </button>
              </fieldset>
            );
          })}

          <button
            type="button"
            className="btn btn-small"
            onClick={() => patch({ splitRules: [...state.splitRules, emptyRule(fallbackClusterId)] })}
          >
            <Plus size={12} strokeWidth={1.5} aria-hidden="true" />
            {t("gateway.routes.form.addRule")}
          </button>
        </div>
      </Field>
    </>
  );
}
