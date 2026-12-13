import { defineStore } from 'pinia'
import { ref } from 'vue'
import { eventsApi } from '@/services/eventsApi'
import type {
  CrimeEventDto,
  CrimeEventWriteDto,
  EventRole,
  MapPointDto,
  MapPointsQuery,
} from '@/types/api'

/** The marker for an event, or null when it has no coordinates and so no marker. */
function toMapPoint(e: CrimeEventDto): MapPointDto | null {
  if (typeof e.latitude !== 'number' || typeof e.longitude !== 'number') return null
  return {
    id: e.id,
    title: e.title,
    latitude: e.latitude,
    longitude: e.longitude,
    severity: e.severity,
    eventType: e.eventType,
    occurredAt: e.occurredAt,
    address: e.address ?? null,
  }
}

/**
 * Pinia store for the crime-event feature. Owns the map's markers (light
 * points from GET /api/events/map-points, all of them, not a page), the
 * currently-selected event (loaded via GET /api/events/{id}, which returns
 * detail with persons + links), and status flags for the UI.
 *
 * All API calls are funnelled through <see cref="eventsApi"/> — components
 * never touch axios themselves.
 */
export const useEventsStore = defineStore('events', () => {
  const points = ref<MapPointDto[]>([])
  /** The server returned only the newest points; older events have no marker. */
  const truncated = ref(false)
  const selected = ref<CrimeEventDto | null>(null)
  const isLoading = ref(false)
  const error = ref<string | null>(null)

  async function fetchMapPoints(query: MapPointsQuery = {}): Promise<void> {
    isLoading.value = true
    error.value = null
    try {
      const result = await eventsApi.mapPoints(query)
      points.value = result.items
      truncated.value = result.truncated
    } catch (err) {
      error.value = err instanceof Error ? err.message : 'Failed to load events.'
      throw err
    } finally {
      isLoading.value = false
    }
  }

  async function select(id: string): Promise<void> {
    selected.value = await eventsApi.get(id)
  }

  async function refreshSelected(): Promise<void> {
    if (!selected.value) return
    selected.value = await eventsApi.get(selected.value.id)
  }

  function clearSelection(): void {
    selected.value = null
  }

  /** Forgets everything loaded, e.g. on sign-out. */
  function reset(): void {
    points.value = []
    truncated.value = false
    selected.value = null
    error.value = null
  }

  async function create(body: CrimeEventWriteDto): Promise<CrimeEventDto> {
    const created = await eventsApi.create(body)
    const point = toMapPoint(created)
    if (point) points.value.push(point)
    return created
  }

  /**
   * PUT with the version in <paramref name="body"/>; a stale version is
   * rejected with 409. The map marker (removed if the coordinates were
   * cleared) and the open panel are refreshed; the server may also have
   * moved the event to another location.
   */
  async function update(id: string, body: CrimeEventWriteDto): Promise<CrimeEventDto> {
    const updated = await eventsApi.update(id, body)
    const point = toMapPoint(updated)
    const index = points.value.findIndex((e) => e.id === id)
    if (index >= 0) {
      if (point) points.value.splice(index, 1, point)
      else points.value.splice(index, 1)
    } else if (point) {
      points.value.push(point)
    }
    if (selected.value?.id === id) {
      await refreshSelected()
    }
    return updated
  }

  async function remove(id: string): Promise<void> {
    await eventsApi.remove(id)
    points.value = points.value.filter((e) => e.id !== id)
    if (selected.value?.id === id) {
      selected.value = null
    }
  }

  async function assignPerson(
    eventId: string,
    personId: string,
    role: EventRole,
  ): Promise<void> {
    await eventsApi.assignPerson(eventId, personId, role)
    if (selected.value?.id === eventId) {
      await refreshSelected()
    }
  }

  async function unassignPerson(
    eventId: string,
    personId: string,
    role: EventRole,
  ): Promise<void> {
    await eventsApi.unassignPerson(eventId, personId, role)
    if (selected.value?.id === eventId) {
      await refreshSelected()
    }
  }

  async function linkEvent(
    fromId: string,
    toId: string,
    note?: string | null,
  ): Promise<void> {
    await eventsApi.link(fromId, toId, note ?? null)
    if (selected.value?.id === fromId || selected.value?.id === toId) {
      await refreshSelected()
    }
  }

  async function unlinkEvent(fromId: string, toId: string): Promise<void> {
    await eventsApi.unlink(fromId, toId)
    if (selected.value?.id === fromId || selected.value?.id === toId) {
      await refreshSelected()
    }
  }

  return {
    points,
    truncated,
    selected,
    isLoading,
    error,
    fetchMapPoints,
    select,
    refreshSelected,
    clearSelection,
    reset,
    create,
    update,
    remove,
    assignPerson,
    unassignPerson,
    linkEvent,
    unlinkEvent,
  }
})
