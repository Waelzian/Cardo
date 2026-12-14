import { Plus } from "lucide-react";
import type { UpstreamCluster } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FieldFrame, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ConditionRows } from "./ConditionRows";
import {
  conditionRowIncomplete,
  emptyRule,
  type RouteFormState,
  type SplitRuleRow,
  type SplitTargetRow,
} from "./routeFormModel";
import "../RoutesWorkspace.css";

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
      <h3 className="routes-form-section">{t("gateway.routes.form.upstreamSection")}</h3>

      <div className="f-form-grid">
        <FormField id="gateway-route-cluster" label={t("gateway.routes.form.upstream")}>
          <Select
            value={state.upstreamClusterId}
            onChange={(event) => patch({ upstreamClusterId: event.target.value })}
          >
            {primaryClusters.map((cluster) => (
              <option key={cluster.id} value={cluster.id}>
                {cluster.name}
              </option>
            ))}
          </Select>
        </FormField>
      </div>

      <FieldFrame
        className="routes-split-field"
        label={t("gateway.routes.form.trafficSplit")}
        hint={t("gateway.routes.form.trafficSplitHint")}
      >
        <div className="routes-split-rules">
          {state.splitRules.map((rule, ruleIndex) => {
            const weight = rule.targets.reduce((sum, target) => sum + (target.weight || 0), 0);
            const conditionsInvalid =
              rule.conditions.length === 0 || rule.conditions.some(conditionRowIncomplete);

            return (
              <fieldset className="routes-split-rule" key={ruleIndex}>
                <legend>
                  <span className="f-plugin-code">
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
                  <span className="f-field__hint">
                    {t("gateway.routes.form.conditionIncomplete")}
                  </span>
                ) : null}

                <div className="routes-rows">
                  {rule.targets.map((target, targetIndex) => (
                    <div className="routes-line" key={targetIndex}>
                      <Select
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
                      </Select>
                      <Input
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
                      <Button
                        size="small"
                        variant="quiet"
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
                      </Button>
                    </div>
                  ))}

                  <div className="routes-split-foot">
                    <Button
                      size="small"
                      variant="secondary"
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
                    </Button>
                    {weight <= 0 ? (
                      <span className="f-field__hint">{t("gateway.routes.form.weightHint")}</span>
                    ) : null}
                  </div>
                </div>

                <Button
                  size="small"
                  variant="quiet"
                  className="routes-line-add"
                  onClick={() =>
                    patch({
                      splitRules: state.splitRules.filter((_, position) => position !== ruleIndex),
                    })
                  }
                >
                  {t("gateway.routes.form.removeRule")}
                </Button>
              </fieldset>
            );
          })}

          <Button
            size="small"
            variant="secondary"
            className="routes-line-add"
            onClick={() => patch({ splitRules: [...state.splitRules, emptyRule(fallbackClusterId)] })}
          >
            <Plus size={12} strokeWidth={1.5} aria-hidden="true" />
            {t("gateway.routes.form.addRule")}
          </Button>
        </div>
      </FieldFrame>
    </>
  );
}
