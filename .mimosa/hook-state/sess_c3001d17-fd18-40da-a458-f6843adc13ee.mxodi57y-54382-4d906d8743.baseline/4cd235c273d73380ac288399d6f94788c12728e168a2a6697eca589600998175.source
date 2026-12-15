import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { setStepUpHandler, type StepUpRequirement } from "@/shared/api";
import { StepUpDialog } from "@/shared/components/stepup/StepUpDialog";

type Pending = {
  requirement: StepUpRequirement;
  resolve: (verified: boolean) => void;
};

/**
 * Global sensitive-action gate. The HTTP client asks for a step-up when a
 * request returns 403 reauth_required / mfa_enrollment_required and retries
 * the original request once verification succeeds.
 */
export function StepUpProvider({
  children,
  allowPasskey = true,
}: {
  children: ReactNode;
  /** 面板与 IdP 不同 origin，WebAuthn 只能由门户完成。 */
  allowPasskey?: boolean;
}) {
  const [pending, setPending] = useState<Pending | null>(null);
  const pendingRef = useRef<Pending | null>(null);

  const finish = useCallback((verified: boolean) => {
    const current = pendingRef.current;
    if (!current) {
      return;
    }

    pendingRef.current = null;
    setPending(null);
    current.resolve(verified);
  }, []);

  useEffect(() => {
    setStepUpHandler((requirement) => {
      if (pendingRef.current) {
        pendingRef.current.resolve(false);
      }

      return new Promise<boolean>((resolve) => {
        const next = { requirement, resolve };
        pendingRef.current = next;
        setPending(next);
      });
    });

    return () => {
      setStepUpHandler(null);
      if (pendingRef.current) {
        pendingRef.current.resolve(false);
        pendingRef.current = null;
      }
    };
  }, []);

  return (
    <>
      {children}
      {pending ? (
        <StepUpDialog
          key={`${pending.requirement.error}-${pending.requirement.windowSeconds ?? 0}`}
          requirement={pending.requirement}
          allowPasskey={allowPasskey}
          onResolved={finish}
        />
      ) : null}
    </>
  );
}
