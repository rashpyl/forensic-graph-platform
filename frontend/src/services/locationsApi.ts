import apiClient from './apiClient'
import type { LocationDto } from '@/types/api'

/**
 * Thin wrapper around the read-only /api/locations surface. Locations are
 * maintained by the server as events are created, moved and deleted.
 */
export const locationsApi = {
  async get(id: string): Promise<LocationDto> {
    const { data } = await apiClient.get<LocationDto>(`/api/locations/${id}`)
    return data
  },
}
