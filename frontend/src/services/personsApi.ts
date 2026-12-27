import apiClient from './apiClient'
import type {
  LinkSuggestionDto,
  PagedResult,
  PersonAssociationDto,
  PersonAssociationWriteDto,
  PersonDto,
  PersonListItemDto,
  PersonListQuery,
  PersonWriteDto,
} from '@/types/api'

/**
 * Thin wrapper around the /api/persons surface.
 * <c>list({ q })</c> doubles as the autocomplete backend for the map UI.
 * Associations are addressed by the other person's id, in either direction.
 * Suggestions are computed by the server on every request and never stored;
 * confirming one is an ordinary addAssociation, dismissing one hides the pair.
 */
export const personsApi = {
  async list(query: PersonListQuery = {}): Promise<PagedResult<PersonListItemDto>> {
    const { data } = await apiClient.get<PagedResult<PersonListItemDto>>('/api/persons', {
      params: query,
    })
    return data
  },

  async get(id: string): Promise<PersonDto> {
    const { data } = await apiClient.get<PersonDto>(`/api/persons/${id}`)
    return data
  },

  async create(body: PersonWriteDto): Promise<PersonDto> {
    const { data } = await apiClient.post<PersonDto>('/api/persons', body)
    return data
  },

  async update(id: string, body: PersonWriteDto): Promise<PersonDto> {
    const { data } = await apiClient.put<PersonDto>(`/api/persons/${id}`, body)
    return data
  },

  async remove(id: string): Promise<void> {
    await apiClient.delete(`/api/persons/${id}`)
  },

  async listAssociations(id: string): Promise<PersonAssociationDto[]> {
    const { data } = await apiClient.get<PersonAssociationDto[]>(`/api/persons/${id}/associations`)
    return data
  },

  async addAssociation(id: string, body: PersonAssociationWriteDto): Promise<PersonAssociationDto> {
    const { data } = await apiClient.post<PersonAssociationDto>(`/api/persons/${id}/associations`, body)
    return data
  },

  async updateAssociation(
    id: string,
    otherId: string,
    body: PersonAssociationWriteDto,
  ): Promise<PersonAssociationDto> {
    const { data } = await apiClient.put<PersonAssociationDto>(
      `/api/persons/${id}/associations/${otherId}`,
      body,
    )
    return data
  },

  async removeAssociation(id: string, otherId: string): Promise<void> {
    await apiClient.delete(`/api/persons/${id}/associations/${otherId}`)
  },

  async listSuggestions(id: string, limit = 10): Promise<LinkSuggestionDto[]> {
    const { data } = await apiClient.get<LinkSuggestionDto[]>(`/api/persons/${id}/suggestions`, {
      params: { limit },
    })
    return data
  },

  async dismissSuggestion(id: string, otherId: string, reason: string | null): Promise<void> {
    await apiClient.post(`/api/persons/${id}/suggestions/${otherId}/dismissal`, { reason })
  },

  async restoreSuggestion(id: string, otherId: string): Promise<void> {
    await apiClient.delete(`/api/persons/${id}/suggestions/${otherId}/dismissal`)
  },
}
