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
 */
export const useUiStore = defineStore('ui', () => {
  const isPickingLocation = ref(false)
  const isNewEventDialogOpen = ref(false)
  const pendingLocation = ref<{ lat: number; lng: number } | null>(null)
  const editingEvent = ref<CrimeEventDto | null>(null)
  const editingPerson = ref<PersonDto | null>(null)

  const isNewPersonDialogOpen = ref(false)
  const isAboutModalOpen = ref(false)
  const isChangePasswordDialogOpen = ref(false)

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

  return {
    isPickingLocation,
    isNewEventDialogOpen,
    pendingLocation,
    editingEvent,
    editingPerson,
    isNewPersonDialogOpen,
    isAboutModalOpen,
    isChangePasswordDialogOpen,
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
  }
})
