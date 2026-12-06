import type { AssociationType } from '@/types/api'

/**
 * Display labels for person ↔ person association types and confidence levels,
 * in the order offered in forms. Type values are the camelCase strings the API
 * sends and accepts; confidence is 1 (weakest) to 5 (confirmed).
 */
export const associationTypeLabels: Record<AssociationType, string> = {
  family: 'Family',
  partner: 'Partner',
  friend: 'Friend',
  accomplice: 'Accomplice',
  businessContact: 'Business contact',
  phoneContact: 'Phone contact',
  other: 'Other',
}

export const associationTypes = Object.keys(associationTypeLabels) as AssociationType[]

export function labelForAssociationType(type: AssociationType): string {
  return associationTypeLabels[type] ?? type
}

export const confidenceLabels: Record<number, string> = {
  1: 'Unconfirmed lead',
  2: 'Weak',
  3: 'Probable',
  4: 'Strong',
  5: 'Confirmed',
}

export const confidenceLevels = [1, 2, 3, 4, 5]

export const DEFAULT_CONFIDENCE = 3

export function labelForConfidence(confidence: number): string {
  return confidenceLabels[confidence] ?? String(confidence)
}
