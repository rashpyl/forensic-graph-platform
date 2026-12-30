import { defineStore } from 'pinia'
import { ref } from 'vue'
import type { CrimeEventDto, PersonDto } from '@/types/api'

/**
 * UI-only state that does not belong on the domain stores. Currently owns:
 *  - Location-picking mode for the map's "New Event" flow.
 *  - The pending coordinates handed from the map into <c>NewEventDialog</c>.
 *  - Open/closed flags for the modal dialogs and the About modal.
 *  - The event / person being edited: the "new" dialogs switch to edit mode
 *    while one is set.
 *  - Where the map was looked at and its period filter, so coming back to it shows
 *    the same thing.
 */

/** Centre and zoom of the map; kept for the browser tab and dropped on sign-out. */
export interface MapViewState {
  lat: number
  lng: number
  zoom: number
}

const MAP_VIEW_KEY = 'fg.map.view'

function loadMapView(): MapViewState | null {
  try {
    const raw = JSON.parse(sessionStorage.getItem(MAP_VIEW_KEY) ?? 'null') as Partial<MapViewState> | null
    return raw && Number.isFinite(raw.lat) && Number.isFinite(raw.lng) && Number.isFinite(raw.zoom)
      ? { lat: raw.lat!, lng: raw.lng!, zoom: raw.zoom! }
      : null
  } catch {
    return null
  }
}

/** Events of one case to mark on the map. */
export interface CaseOnMap {
  eventId: string
  points: { id: string; lat: number; lng: number; title: string }[]
}

export const useUiStore = defineStore('ui', () => {
  const isPickingLocation = ref(false)
  const isNewEventDialogOpen = ref(false)
  const pendingLocation = ref<{ lat: number; lng: number } | null>(null)
  const editingEvent = ref<CrimeEventDto | null>(null)
  const editingPerson = ref<PersonDto | null>(null)

  const isNewPersonDialogOpen = ref(false)
  const isAboutModalOpen = ref(false)
  const isChangePasswordDialogOpen = ref(false)
  const mapView = ref<MapViewState | null>(loadMapView())
  /** Period filter of the map: local days `yyyy-MM-dd`, both included; empty means no limit. */
  const mapFrom = ref('')
  const mapTo = ref('')
  /** The events of a case marked on the map (Case analysis → Show the case on the map). */
  const caseOnMap = ref<CaseOnMap | null>(null)

  function showCaseOnMap(eventId: string, points: CaseOnMap['points']): void {
    caseOnMap.value = { eventId, points }
  }

  function clearCaseOnMap(): void {
    caseOnMap.value = null
  }

  function startPickingLocation(): void {
    isPickingLocation.value = true
  }

  function cancelPicking(): void {
    isPickingLocation.value = false
    pendingLocation.value = null
  }

  function locationPicked(lat: number, lng: number): void {
    pendingLocation.value = { lat, lng }
    editingEvent.value = null
    isPickingLocation.value = false
    isNewEventDialogOpen.value = true
  }

  function openEditEventDialog(event: CrimeEventDto): void {
    editingEvent.value = event
    isNewEventDialogOpen.value = true
  }

  function closeNewEventDialog(): void {
    isNewEventDialogOpen.value = false
    pendingLocation.value = null
    editingEvent.value = null
  }

  function openNewPersonDialog(): void {
    editingPerson.value = null
    isNewPersonDialogOpen.value = true
  }

  function openEditPersonDialog(person: PersonDto): void {
    editingPerson.value = person
    isNewPersonDialogOpen.value = true
  }

  function closeNewPersonDialog(): void {
    isNewPersonDialogOpen.value = false
    editingPerson.value = null
  }

  function openAboutModal(): void {
    isAboutModalOpen.value = true
  }

  function closeAboutModal(): void {
    isAboutModalOpen.value = false
  }

  function openChangePasswordDialog(): void {
    isChangePasswordDialogOpen.value = true
  }

  function closeChangePasswordDialog(): void {
    isChangePasswordDialogOpen.value = false
  }

  function saveMapView(view: MapViewState): void {
    mapView.value = view
    try {
      sessionStorage.setItem(MAP_VIEW_KEY, JSON.stringify(view))
    } catch {
      // Storage may be unavailable; the view is still kept for this page load.
    }
  }

  function resetMapView(): void {
    mapView.value = null
    mapFrom.value = ''
    mapTo.value = ''
    try {
      sessionStorage.removeItem(MAP_VIEW_KEY)
    } catch {
      // Nothing to remove.
    }
  }

  return {
    caseOnMap,
    showCaseOnMap,
    clearCaseOnMap,
    isPickingLocation,
    isNewEventDialogOpen,
    pendingLocation,
    editingEvent,
    editingPerson,
    isNewPersonDialogOpen,
    isAboutModalOpen,
    isChangePasswordDialogOpen,
    mapView,
    mapFrom,
    mapTo,
    startPickingLocation,
    cancelPicking,
    locationPicked,
    openEditEventDialog,
    closeNewEventDialog,
    openNewPersonDialog,
    openEditPersonDialog,
    closeNewPersonDialog,
    openAboutModal,
    closeAboutModal,
    openChangePasswordDialog,
    closeChangePasswordDialog,
    saveMapView,
    resetMapView,
  }
})
