const dateTime = new Intl.DateTimeFormat('es-CL', { dateStyle: 'medium', timeStyle: 'short' });

export function formatDateTime(value: string | null) {
  return value ? dateTime.format(new Date(value)) : '—';
}

export function hoursSince(value: string | null, now = Date.now()) {
  return value ? Math.max(0, Math.floor((now - new Date(value).getTime()) / 3_600_000)) : null;
}
