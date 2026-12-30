import apiClient from './apiClient'
import type { GraphDto, GraphPathDto, GraphForecastsDto, PredictedEventLinkDto, PredictedLinkDto } from '@/types/api'

/**
 * Thin wrapper around the read-only /api/graph surface. Nodes are addressed as
 * `"{type}:{id}"` (`event:…`, `person:…`, `location:…`). A query the server could not
 * finish in time is rejected with 503 and a message suggesting a smaller depth.
 */
export const graphApi = {
  /** Nodes within `depth` (1–3) edges of `node`, at most `limit` (10–300), nearest first. */
  async neighborhood(node: string, depth: number, limit: number): Promise<GraphDto> {
    const { data } = await apiClient.get<GraphDto>('/api/graph/neighborhood', {
      params: { node, depth, limit },
    })
    return data
  },

  /**
   * The shortest path of at most `maxDepth` (1–6) edges; `found: false` when there is none.
   * `ignorePlacesAndOfficers` keeps it off places and officer-only persons.
   */
  async path(from: string, to: string, maxDepth = 4, ignorePlacesAndOfficers = false): Promise<GraphPathDto> {
    const { data } = await apiClient.get<GraphPathDto>('/api/graph/path', {
      params: { from, to, maxDepth, ...(ignorePlacesAndOfficers ? { ignorePlacesAndOfficers } : {}) },
    })
    return data
  },

  /**
   * The best `limit` (1–100) suggested associations among the given persons (at most 300),
   * one per pair. A read sent as POST because the id list does not fit into a URL.
   */
  async suggestions(personIds: string[], limit = 20): Promise<PredictedLinkDto[]> {
    const { data } = await apiClient.post<PredictedLinkDto[]>('/api/graph/suggestions', { personIds, limit })
    return data
  },

  /** The best `limit` (1–100) suggested links among the given events (at most 300), from the event-link model. */
  async eventSuggestions(eventIds: string[], limit = 10): Promise<PredictedEventLinkDto[]> {
    const { data } = await apiClient.post<PredictedEventLinkDto[]>('/api/graph/event-suggestions', { eventIds, limit })
    return data
  },

  /** Possible next events of the cases these events belong to, most likely first (at most 10). */
  async forecasts(eventIds: string[]): Promise<GraphForecastsDto> {
    const { data } = await apiClient.post<GraphForecastsDto>('/api/graph/forecasts', { eventIds })
    return data
  },
}
