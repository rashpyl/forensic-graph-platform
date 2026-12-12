/**
 * Types mirroring the C# DTOs on the wire.
 * Kept in one file so any drift with the backend surfaces here first —
 * do NOT let the components define their own event / person shapes.
 */

export type EventRole =
  | 'victim'
  | 'suspect'
  | 'witness'
  | 'perpetrator'
  | 'reporter'
  | 'officer'

export interface EventPersonDto {
  personId: string
  firstName: string
  lastName: string
  role: EventRole
}

export interface EventLinkDto {
  fromEventId: string
  toEventId: string
  otherEventId: string
  otherEventTitle: string
  note?: string | null
  createdAt: string
}

/** Crime-event category; mirrors the backend EventType enum. */
export type EventType =
  | 'theft'
  | 'burglary'
  | 'robbery'
  | 'assault'
  | 'drugOffense'
  | 'fraud'
  | 'vandalism'
  | 'publicDisorder'
  | 'homicide'
  | 'other'

export interface CrimeEventDto {
  id: string
  title: string
  eventType: EventType
  description?: string | null
  address?: string | null
  occurredAt: string
  severity: number
  latitude?: number | null
  longitude?: number | null
  /** Location node the event belongs to (events within 50 m share one); absent without coordinates. */
  locationId?: string | null
  persons: EventPersonDto[]
  links: EventLinkDto[]
  createdAt: string
  updatedAt: string
  /** Row version; send it back when updating so concurrent edits are detected. */
  version: number
}

export interface CrimeEventWriteDto {
  title: string
  eventType: EventType
  description?: string | null
  address?: string | null
  occurredAt: string
  severity: number
  latitude?: number | null
  longitude?: number | null
  version?: number
}

export interface PersonDto {
  id: string
  firstName: string
  lastName: string
  citizenships: string[]
  passportNumbers: string[]
  phones: string[]
  physicalDescription?: string | null
  createdAt: string
  updatedAt: string
  version: number
}

export interface PersonWriteDto {
  firstName: string
  lastName: string
  citizenships: string[]
  passportNumbers: string[]
  phones: string[]
  physicalDescription?: string | null
  version?: number
}

/** Kind of relationship between two persons; mirrors the backend AssociationType enum. */
export type AssociationType =
  | 'family'
  | 'partner'
  | 'friend'
  | 'accomplice'
  | 'businessContact'
  | 'phoneContact'
  | 'other'

/** An undirected person ↔ person association, seen from one of the two persons. */
export interface PersonAssociationDto {
  otherPersonId: string
  otherPersonName: string
  type: AssociationType
  /** 1 (unconfirmed lead) to 5 (confirmed). */
  confidence: number
  note?: string | null
  createdAt: string
  updatedAt: string
  version: number
}

export interface PersonAssociationWriteDto {
  /** Required on create; the pair cannot be changed later. */
  otherPersonId?: string
  type: AssociationType
  confidence: number
  note?: string | null
  /** On update, the version last read; a mismatch is rejected with 409. */
  version?: number
}

export interface LocationEventDto {
  id: string
  title: string
  eventType: EventType
  occurredAt: string
  severity: number
}

/** A place shared by events within 50 m of each other, with its events newest first. */
export interface LocationDto {
  id: string
  latitude: number
  longitude: number
  address?: string | null
  events: LocationEventDto[]
}

export interface PagedResult<T> {
  items: T[]
  totalCount: number
  page: number
  pageSize: number
}

export interface CrimeEventListQuery {
  page?: number
  pageSize?: number
  from?: string
  to?: string
  minSeverity?: number
  maxSeverity?: number
  /** Only these types; sent as repeated <c>types=</c> parameters. */
  types?: EventType[]
}

/** A light marker from <c>GET /api/events/map-points</c>; always has coordinates. */
export interface MapPointDto {
  id: string
  title: string
  latitude: number
  longitude: number
  severity: number
  eventType: EventType
  occurredAt: string
  address: string | null
}

export interface MapPointsResult {
  items: MapPointDto[]
  /** True when more events matched than the server cap and only the newest were returned. */
  truncated: boolean
}

export interface MapPointsQuery {
  from?: string
  to?: string
  /** Only these types; sent as repeated <c>types=</c> parameters. */
  types?: EventType[]
}

export interface PersonListQuery {
  page?: number
  pageSize?: number
  q?: string
}

export type UserRole = 'Admin' | 'Analyst' | 'Viewer'

export const USER_ROLES: UserRole[] = ['Admin', 'Analyst', 'Viewer']

export interface CurrentUserDto {
  id: string
  email: string
  displayName: string
  role: UserRole
}

export interface UserDto extends CurrentUserDto {
  isLocked: boolean
  createdAt: string
}

export interface CreateUserRequest {
  email: string
  displayName: string
  role: UserRole
  password: string
}

export interface AuditEntryDto {
  id: number
  occurredAt: string
  userId?: string | null
  userName: string
  action: 'Created' | 'Updated' | 'Deleted'
  entityType: string
  entityId: string
  /** JSON object: property -> { old, new } */
  changes: string
}

export interface AuditQuery {
  entityType?: string
  entityId?: string
  userId?: string
  page?: number
  pageSize?: number
}
