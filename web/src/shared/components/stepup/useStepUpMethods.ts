import { useQuery } from "@tanstack/react-query";
import { useEffect, useMemo, useState } from "react";
import { accountApi } from "@/shared/api";
import type { StepUpMethod } from "@/shared/components/stepup/StepUpForms";
import { isPasskeySupported } from "@/shared/lib/webauthn";

type Requirement = "mfa" | "reauth" | null;

/**
 * 步骤认证的可用方式与当前选中项。
 * mfa 级不给密码（它要求第二因素）；reauth 级接受任一近期因素，包括 TOTP。
 */
export function useStepUpMethods(
  required: Requirement,
  enabled: boolean,
  allowPasskey = true,
) {
  const query = useQuery({
    queryKey: ["step-up-methods"],
    queryFn: accountApi.stepUpMethods,
    enabled,
    retry: false,
    staleTime: 0,
  });

  const availableMethods = useMemo(() => {
    if (!query.data) {
      return [] as StepUpMethod[];
    }

    const list: StepUpMethod[] = [];
    if (required !== "mfa" && query.data.password) {
      list.push("pwd");
    }

    if (query.data.totp) {
      list.push("otp");
    }

    if (allowPasskey && query.data.passkey && isPasskeySupported()) {
      list.push("fido");
    }

    if (query.data.recovery) {
      list.push("recovery");
    }

    return list;
  }, [allowPasskey, query.data, required]);

  const reauthMethods = useMemo(() => {
    if (!query.data) {
      return [] as StepUpMethod[];
    }

    const list: StepUpMethod[] = [];
    if (query.data.password) {
      list.push("pwd");
    }

    if (query.data.totp) {
      list.push("otp");
    }

    if (allowPasskey && query.data.passkey && isPasskeySupported()) {
      list.push("fido");
    }

    if (query.data.recovery) {
      list.push("recovery");
    }

    return list;
  }, [allowPasskey, query.data]);

  const [method, setMethod] = useState<StepUpMethod>("pwd");
  const [reauthMethod, setReauthMethod] = useState<StepUpMethod>("pwd");

  useEffect(() => {
    if (availableMethods.length === 0 || availableMethods.includes(method)) {
      return;
    }

    setMethod(availableMethods[0]);
  }, [availableMethods, method]);

  useEffect(() => {
    if (reauthMethods.length === 0 || reauthMethods.includes(reauthMethod)) {
      return;
    }

    setReauthMethod(reauthMethods[0]);
  }, [reauthMethods, reauthMethod]);

  return {
    query,
    availableMethods,
    method,
    setMethod,
    reauthMethods,
    reauthMethod,
    setReauthMethod,
  };
}
