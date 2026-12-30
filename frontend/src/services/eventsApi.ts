import apiClient from './apiClient'
import type {
  CaseDto,
  CrimeEventDto,
  EventForecastDto,
  CrimeEventListQuery,
  CrimeEventWriteDto,
  EventRole,
  EventSuggestionRunDto,
  EventSuggestionsDto,
  MapPointsQuery,
  MapPointsResult,
  PagedResult,
} from '@/types/api'

/**
 * Thin wrapper around the /api/events surface. Every call returns the raw
 * DTOs from the backend — component code should not touch axios directly.
 */
export const eventsApi = {
  async list(query: CrimeEventListQuery = {}): Promise<PagedResult<CrimeEventDto>> {
    const { data } = await apiClient.get<PagedResult<CrimeEventDto>>('/api/events', {
      params: query,
      // ASP.NET binds arrays from repeated keys (types=a&types=b), not types[]=a.
      paramsSerializer: { indexes: null },
    })
    return data
  },

  /** Every geolocated event as a marker, without paging (capped on the server). */
  async mapPoints(query: MapPointsQuery = {}): Promise<MapPointsResult> {
    const { data } = await apiClient.get<MapPointsResult>('/api/events/map-points', {
      params: query,
      paramsSerializer: { indexes: null },
    })
    return data
  },

  async get(id: string): Promise<CrimeEventDto> {
    const { data } = await apiClient.get<CrimeEventDto>(`/api/events/${id}`)
    return data
  },

  async create(body: CrimeEventWriteDto): Promise<CrimeEventDto> {
    const { data } = await apiClient.post<CrimeEventDto>('/api/events', body)
    return data
  },

  async update(id: string, body: CrimeEventWriteDto): Promise<CrimeEventDto> {
    const { data } = await apiClient.put<CrimeEventDto>(`/api/events/${id}`, body)
    return data
  },

  async remove(id: string): Promise<void> {
    await apiClient.delete(`/api/events/${id}`)
  },

  async assignPerson(eventId: string, personId: string, role: EventRole): Promise<void> {
    await apiClient.post(`/api/events/${eventId}/persons`, { personId, role })
  },

  async unassignPerson(eventId: string, personId: string, role: EventRole): Promise<void> {
    await apiClient.delete(`/api/events/${eventId}/persons/${personId}`, {
      params: { role },
    })
  },

  async link(fromId: string, toEventId: string, note?: string | null): Promise<void> {
    await apiClient.post(`/api/events/${fromId}/links`, { toEventId, note })
  },

  async unlink(fromId: string, toEventId: string): Promise<void> {
    await apiClient.delete(`/api/events/${fromId}/links/${toEventId}`)
  },

  /** Possibly related events from the event-link model, with the run they come from. */
  /** The case of the event: every event joined to it by recorded links (at most 500). */
  async case(id: string): Promise<CaseDto> {
    const { data } = await apiClient.get<CaseDto>(`/api/events/${id}/case`)
    return data
  },

  /** The forecast of the next event of the event's case. */
  async forecast(id: string): Promise<EventForecastDto> {
    const { data } = await apiClient.get<EventForecastDto>(`/api/events/${id}/forecast`)
    return data
  },

  async suggestions(id: string): Promise<EventSuggestionsDto> {
    const { data } = await apiClient.get<EventSuggestionsDto>(`/api/events/${id}/suggestions`)
    return data
  },

  async dismissSuggestion(id: string, otherId: string, reason: string | null): Promise<void> {
    await apiClient.post(`/api/events/${id}/suggestions/${otherId}/dismissal`, { reason })
  },

  async restoreSuggestion(id: string, otherId: string): Promise<void> {
    await apiClient.delete(`/api/events/${id}/suggestions/${otherId}/dismissal`)
  },

  /** The latest run of the event-link model, or null if it never ran. */
  async latestSuggestionRun(): Promise<EventSuggestionRunDto | null> {
    const response = await apiClient.get<EventSuggestionRunDto>('/api/events/suggestion-runs/latest')
    return response.status === 204 ? null : response.data
  },
}
