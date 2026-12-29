import apiClient from './apiClient'
import type { StatisticsDto } from '@/types/api'

/** The statistics module, GET /api/statistics. */
export const statisticsApi = {
  /**
   * `from` and `to` (ISO-8601, `to` exclusive) limit the event counts, the monthly trend
   * and the hotspots; the network figures always cover the whole database.
   */
  async get(from?: string, to?: string): Promise<StatisticsDto> {
    const { data } = await apiClient.get<StatisticsDto>('/api/statistics', {
      params: { ...(from ? { from } : {}), ...(to ? { to } : {}) },
    })
    return data
  },
}
