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
  | 'trafficOffense'
  | 'vehicleTheft'
  | 'harassment'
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

/** A person in the list and in autocomplete, with a short event history. */
export interface PersonListItemDto extends PersonDto {
  /** Distinct events the person takes part in, in any role. */
  eventCount: number
  /** The most recent event by date; absent when the person has none. */
  lastEvent?: PersonLastEventDto | null
}

export interface PersonLastEventDto {
  id: string
  title: string
  address?: string | null
  occurredAt: string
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

/**
 * How two persons are connected in the suggestion graph: a recorded association
 * and/or events in which both were Suspect or Perpetrator.
 */
export interface PersonLinkDto {
  associationType?: AssociationType | null
  sharedOffenceEvents: number
}

/** A common contact behind a suggestion and its Adamic–Adar weight, 1 / ln(contacts). */
export interface CommonContactDto {
  personId: string
  personName: string
  weight: number
  /** Link between the person the suggestion is for and this contact. */
  toPerson: PersonLinkDto
  /** Link between the suggested person and this contact. */
  toSuggested: PersonLinkDto
}

/**
 * A suggested association: computed on request, never stored. A hypothesis for an
 * analyst to check, not a recorded fact.
 */
export interface LinkSuggestionDto {
  personId: string
  personName: string
  /** Adamic–Adar score: the sum of the weights of all common contacts. */
  score: number
  commonContactCount: number
  /** The strongest common contacts (at most 5). */
  commonContacts: CommonContactDto[]
}

/** A suggestion between two persons shown in the graph; `suggestion` describes the other person. */
export interface PredictedLinkDto {
  personAId: string
  suggestion: LinkSuggestionDto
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

/** Node kinds of the graph. Node ids look like `"{type}:{entityId}"`. */
export type GraphNodeType = 'event' | 'person' | 'location'

/** Edge kinds of the graph. Every edge is undirected. */
export type GraphEdgeType = 'involvedIn' | 'linkedTo' | 'locatedAt' | 'associatedWith'

/**
 * One node of <c>GET /api/graph/neighborhood</c> or <c>/path</c>. Event fields are set
 * only for events, <c>address</c> and <c>eventCount</c> only for locations.
 */
export interface GraphNodeDto {
  id: string
  type: GraphNodeType
  entityId: string
  /** Event title, person name, or location address (coordinates when there is none). */
  label: string
  /** Edges from the start node; on a path, the step number. */
  depth: number
  eventType?: EventType | null
  severity?: number | null
  occurredAt?: string | null
  address?: string | null
  /** All events at the location, including those not in the graph. */
  eventCount?: number | null
  /** Neighbours of this node left out of this response by the depth or the limit. */
  hiddenNeighbours: number
}

/**
 * One undirected edge. The id does not depend on the direction the edge was reached
 * from, so graphs from several requests merge without duplicates.
 */
export interface GraphEdgeDto {
  id: string
  source: string
  target: string
  type: GraphEdgeType
  /** <c>involvedIn</c>: every role of the person in the event. */
  roles?: EventRole[] | null
  /** <c>linkedTo</c> and <c>associatedWith</c>. */
  note?: string | null
  associationType?: AssociationType | null
  /** <c>associatedWith</c>: 1 (unconfirmed lead) to 5 (confirmed). */
  confidence?: number | null
}

export interface GraphDto {
  nodes: GraphNodeDto[]
  edges: GraphEdgeDto[]
  /** True when the node limit cut off part of the graph; the nearest nodes are kept. */
  truncated: boolean
}

/** The shortest path: nodes in order from the start (<c>depth</c> is the step) and its edges. */
export interface GraphPathDto {
  /** False when no path fits the maximum depth; nodes and edges are then empty. */
  found: boolean
  nodes: GraphNodeDto[]
  edges: GraphEdgeDto[]
}

/** One reason behind an event suggestion: a feature group, its effect (positive: towards "related") and the value in words. */
export interface SuggestionFactorDto {
  factor: string
  effect: number
  text: string
}

/** A suggested related event: a hypothesis of the event-link model, not a recorded link. */
export interface EventSuggestionDto {
  eventId: string
  title: string
  eventType: EventType
  occurredAt: string
  address: string | null
  /** The model's estimate, 0 to 1. */
  probability: number
  factors: SuggestionFactorDto[]
  sharedWords: string[]
}

/** When the event-link model last ran and on how much data. */
export interface EventSuggestionRunDto {
  computedAt: string
  modelVersion: string
  trainingLinks: number
  trainingOtherPairs: number
  candidates: number
  suggestions: number
}

export interface EventSuggestionsDto {
  run: EventSuggestionRunDto | null
  suggestions: EventSuggestionDto[]
}

/** A suggested link between two events shown in the graph. */
export interface PredictedEventLinkDto {
  eventAId: string
  eventBId: string
  probability: number
  factors: SuggestionFactorDto[]
  sharedWords: string[]
}

// ── Statistics (§3.4) and case analysis ─────────────────────────

export interface StatisticsTotalsDto {
  /** Events within the period asked for; the other counts are of the whole database. */
  events: number
  persons: number
  locations: number
  eventLinks: number
  associations: number
}

export interface HotspotDto {
  locationId: string
  address: string | null
  latitude: number
  longitude: number
  events: number
  topType: EventType
}

/** Degree = events (any role but officer) + recorded associations. */
export interface CentralPersonDto {
  personId: string
  name: string
  events: number
  associations: number
  degree: number
}

export interface ComponentSizeDto {
  from: number
  /** Missing (or null): no upper bound. */
  to?: number | null
  components: number
  nodes: number
}

export interface ComponentsDto {
  nodes: number
  count: number
  largest: number
  isolated: number
  sizes: ComponentSizeDto[]
}

export interface StatisticsDto {
  from: string | null
  to: string | null
  totals: StatisticsTotalsDto
  byType: { type: EventType; count: number }[]
  bySeverity: { severity: number; count: number }[]
  /** One entry per month (first day, UTC), empty months included. */
  monthly: { month: string; count: number }[]
  hotspots: HotspotDto[]
  centralPersons: CentralPersonDto[]
  components: ComponentsDto
}

export interface CaseEventDto {
  id: string
  title: string
  eventType: EventType
  occurredAt: string
  severity: number
  locationId: string | null
  address: string | null
  latitude: number | null
  longitude: number | null
}

/** The events joined to an event by recorded links, directly or through others; oldest first. */
export interface CaseDto {
  eventId: string
  events: CaseEventDto[]
  links: number
  truncated: boolean
}

// ── Forecast of the next event of a case ────────────────────────

/** The batch run; the forecasts look ahead from `asOf` and use nothing that happened later. */
export interface ForecastRunDto {
  computedAt: string
  asOf: string
  /** IANA zone the hours and weekdays are counted in. */
  timeZone: string
  modelVersion: string
  snapshots: number
  continued: number
  nextEvents: number
}

export interface ForecastPlaceDto {
  eventId: string
  locationId?: string | null
  address?: string | null
  latitude?: number | null
  longitude?: number | null
  visits: number
  share: number
}

/** The possible next event of a case: a hypothesis, never a recorded event. */
export interface CaseForecastDto {
  /** The case the forecast was made from, oldest first. */
  caseEventIds: string[]
  lastEventAt: string
  probability7: number
  probability30: number
  isLikely: boolean
  types: { type: EventType; probability: number }[]
  /** 24 shares, or empty. */
  hours: number[]
  /** 7 shares, Monday first, or empty. */
  weekdays: number[]
  places: ForecastPlaceDto[]
  radiusKm?: number | null
  factors: SuggestionFactorDto[]
  /** The case has other events now than when the forecast was made. */
  isStale: boolean
  /** The first event that joined the case after the forecast's moment. */
  followedBy?: {
    id: string
    title: string
    eventType: EventType
    occurredAt: string
    address?: string | null
  } | null
}

export interface EventForecastDto {
  run?: ForecastRunDto | null
  forecast?: CaseForecastDto | null
}

export interface GraphForecastsDto {
  run?: ForecastRunDto | null
  forecasts: CaseForecastDto[]
}
