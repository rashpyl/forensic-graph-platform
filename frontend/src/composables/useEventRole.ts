import type { EventRole } from '@/types/api'

/**
 * Display labels for a person's role in an event, in the order offered in
 * forms. Values are the strings the API sends and accepts.
 */
export const eventRoleLabels: Record<EventRole, string> = {
  victim: 'Victim',
  suspect: 'Suspect',
  witness: 'Witness',
  perpetrator: 'Perpetrator',
  reporter: 'Reporter',
  officer: 'Officer',
}

export const eventRoles = Object.keys(eventRoleLabels) as EventRole[]

export function labelForEventRole(role: EventRole): string {
  return eventRoleLabels[role] ?? role
}
