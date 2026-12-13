import apiClient from './apiClient'
import type { GraphDto, GraphPathDto } from '@/types/api'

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
}
