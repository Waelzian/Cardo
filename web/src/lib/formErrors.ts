import type { FormInstance } from 'antd';
import { ApiError } from '../api/http';

/** 把服务端返回的 fieldErrors 落到对应表单字段；返回是否成功映射。 */
export function applyFieldErrors(form: FormInstance, error: unknown): boolean {
  if (!(error instanceof ApiError) || !error.fieldErrors) {
    return false;
  }

  const entries = Object.entries(error.fieldErrors);
  if (entries.length === 0) {
    return false;
  }

  form.setFields(entries.map(([name, errors]) => ({ name, errors })));
  return true;
}
