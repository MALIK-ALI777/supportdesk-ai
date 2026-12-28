// Enum names exactly as the API sends them (JsonStringEnumConverter).
export const TICKET_STATUSES = [
  'Open',
  'InProgress',
  'WaitingOnCustomer',
  'Resolved',
  'Closed',
];

export const TICKET_PRIORITIES = ['Low', 'Medium', 'High', 'Urgent'];

const STATUS_LABELS = {
  Open: 'Open',
  InProgress: 'In progress',
  WaitingOnCustomer: 'Waiting on customer',
  Resolved: 'Resolved',
  Closed: 'Closed',
};

export function statusLabel(status) {
  return STATUS_LABELS[status] ?? status;
}

export function formatDateTime(isoString) {
  if (!isoString) return '—';
  return new Date(isoString).toLocaleString(undefined, {
    dateStyle: 'medium',
    timeStyle: 'short',
  });
}
