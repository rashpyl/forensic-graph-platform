import type { EventType } from '@/types/api'

/**
 * Display labels for the crime-event categories, in the order offered in
 * forms. Values are the camelCase strings the API sends and accepts.
 */
export const eventTypeLabels: Record<EventType, string> = {
  theft: 'Theft',
  burglary: 'Burglary',
  robbery: 'Robbery',
  assault: 'Assault',
  drugOffense: 'Drug offense',
  fraud: 'Fraud',
  vandalism: 'Vandalism',
  publicDisorder: 'Public disorder',
  homicide: 'Homicide',
  trafficOffense: 'Traffic offense',
  vehicleTheft: 'Vehicle theft',
  harassment: 'Harassment',
  other: 'Other',
}

export const eventTypes = Object.keys(eventTypeLabels) as EventType[]

export function labelForEventType(type: EventType): string {
  return eventTypeLabels[type] ?? type
}
