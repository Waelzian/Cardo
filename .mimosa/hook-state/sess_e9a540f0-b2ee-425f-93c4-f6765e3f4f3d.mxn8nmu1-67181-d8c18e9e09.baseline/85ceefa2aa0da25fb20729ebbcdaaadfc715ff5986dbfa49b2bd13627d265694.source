import { useCountUp } from "@/shared/hooks/useCountUp";

/** 信号灯读数：本次会话首次出现时从 0 滚到目标值，之后变化时文字闪一次信号色。 */
export function CountUp({ value, name }: { value: number; name: string }) {
  const { shown, tick } = useCountUp(name, value);

  return (
    // key 绑定变化次数：数值变化时重新挂载，播一次颜色过渡。
    <span className={tick > 0 ? "m-flash-ink" : undefined} key={tick}>
      {shown}
    </span>
  );
}
