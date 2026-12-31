<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { storeToRefs } from 'pinia'

import { useEventsStore } from '@/stores/events'
import { useUiStore } from '@/stores/ui'
import { eventsApi } from '@/services/eventsApi'
import { formatApiError, isConflict } from '@/services/apiError'
import DateInput from '@/components/DateInput.vue'
import { localDateTimeToUtcIso, parseTime24 } from '@/composables/useDateTime'
import { colorForSeverity, labelForSeverity } from '@/composables/useSeverity'
import { eventTypes, labelForEventType } from '@/composables/useEventType'
import type { CrimeEventDto, CrimeEventWriteDto, EventType } from '@/types/api'

/**
 * Modal form for creating or editing a crime event.
 *
 * Create: coordinates are captured on the map first and handed off via
 * <c>ui.pendingLocation</c>; the form POSTs to /api/events.
 * Edit (<c>ui.editingEvent</c> is set): every field is prefilled, including the
 * coordinates, and the form PUTs with the version it was loaded with. A 409
 * means someone else saved in between; the user can reload the latest version.
 * Moving the coordinates lets the server re-assign the event's location.
 *
 * Backend validation errors (FluentValidation) surface inline via the
 * <see cref="formatApiError"/> helper — no toast library needed for the MVP.
 */

const uiStore = useUiStore()
const eventsStore = useEventsStore()
const { isNewEventDialogOpen, pendingLocation, editingEvent } = storeToRefs(uiStore)

const title = ref('')
const eventType = ref<EventType | ''>('')
const description = ref('')
const address = ref('')
const occurredDay = ref('')
const occurredTime = ref('')
const severity = ref(3)
const latitude = ref('')
const longitude = ref('')
const version = ref<number | undefined>(undefined)
const submitting = ref(false)
const error = ref<string | null>(null)
const conflict = ref(false)

const isEdit = computed(() => editingEvent.value !== null)

const coordsLabel = computed(() => {
  if (!pendingLocation.value) return ''
  const { lat, lng } = pendingLocation.value
  return `${lat.toFixed(5)}, ${lng.toFixed(5)}`
})

function resetForm() {
  title.value = ''
  eventType.value = ''
  description.value = ''
  address.value = ''
  setOccurredAt(new Date())
  severity.value = 3
  latitude.value = ''
  longitude.value = ''
  version.value = undefined
  error.value = null
  conflict.value = false
  submitting.value = false
}

function fillFrom(event: CrimeEventDto) {
  title.value = event.title
  eventType.value = event.eventType
  description.value = event.description ?? ''
  address.value = event.address ?? ''
  setOccurredAt(new Date(event.occurredAt))
  severity.value = event.severity
  latitude.value = typeof event.latitude === 'number' ? String(event.latitude) : ''
  longitude.value = typeof event.longitude === 'number' ? String(event.longitude) : ''
  version.value = event.version
}

function setOccurredAt(d: Date): void {
  const pad = (n: number) => String(n).padStart(2, '0')
  occurredDay.value = `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`
  occurredTime.value = `${pad(d.getHours())}:${pad(d.getMinutes())}`
}

watch(isNewEventDialogOpen, (open) => {
  if (!open) return
  resetForm()
  if (editingEvent.value) fillFrom(editingEvent.value)
})

function close() {
  uiStore.closeNewEventDialog()
}

/** Coordinates typed in edit mode: both empty means "no coordinates". */
function parseCoordinates(): { lat: number | null; lng: number | null } | string {
  const latText = latitude.value.trim()
  const lngText = longitude.value.trim()
  if (!latText && !lngText) return { lat: null, lng: null }
  if (!latText || !lngText) return 'Provide both latitude and longitude, or leave both empty.'
  const lat = Number(latText)
  const lng = Number(lngText)
  if (!Number.isFinite(lat) || lat < -90 || lat > 90) return 'Latitude must be a number in [-90, 90].'
  if (!Number.isFinite(lng) || lng < -180 || lng > 180) return 'Longitude must be a number in [-180, 180].'
  return { lat, lng }
}

async function submit() {
  error.value = null
  conflict.value = false

  const time = parseTime24(occurredTime.value)
  const occurredIso = occurredDay.value && time ? localDateTimeToUtcIso(`${occurredDay.value}T${time}`) : null
  if (!occurredIso) {
    error.value = 'Please provide the date (dd.mm.yyyy) and the time (hh:mm, 24 hours) the event occurred.'
    return
  }
  if (!title.value.trim()) {
    error.value = 'Please provide a title.'
    return
  }
  if (!eventType.value) {
    error.value = 'Please choose the event type.'
    return
  }
  if (!description.value.trim()) {
    error.value = 'Please provide a description.'
    return
  }

  let coords: { lat: number | null; lng: number | null }
  if (editingEvent.value) {
    const parsed = parseCoordinates()
    if (typeof parsed === 'string') {
      error.value = parsed
      return
    }
    coords = parsed
  } else {
    if (!pendingLocation.value) return
    coords = { lat: pendingLocation.value.lat, lng: pendingLocation.value.lng }
  }

  const body: CrimeEventWriteDto = {
    title: title.value.trim(),
    eventType: eventType.value,
    description: description.value.trim(),
    address: address.value.trim() || null,
    occurredAt: occurredIso,
    severity: severity.value,
    latitude: coords.lat,
    longitude: coords.lng,
  }

  submitting.value = true
  try {
    if (editingEvent.value) {
      await eventsStore.update(editingEvent.value.id, { ...body, version: version.value })
      close()
    } else {
      const created = await eventsStore.create(body)
      close()
      // Open the newly-created event in the side panel.
      await eventsStore.select(created.id)
    }
  } catch (err) {
    if (isEdit.value && isConflict(err)) {
      conflict.value = true
    } else {
      error.value = formatApiError(err)
    }
  } finally {
    submitting.value = false
  }
}

/** After a 409: refill the form from the server, dropping the local changes. */
async function loadLatest() {
  if (!editingEvent.value) return
  error.value = null
  try {
    const latest = await eventsApi.get(editingEvent.value.id)
    editingEvent.value = latest
    fillFrom(latest)
    conflict.value = false
    if (eventsStore.selected?.id === latest.id) {
      await eventsStore.refreshSelected()
    }
  } catch (err) {
    error.value = formatApiError(err)
  }
}
</script>

<template>
  <div v-if="isNewEventDialogOpen" class="dialog-backdrop" @click.self="close">
    <div class="dialog" role="dialog" aria-labelledby="new-event-title">
      <header class="dialog-header">
        <h2 id="new-event-title">{{ isEdit ? 'Edit event' : 'New crime event' }}</h2>
        <button class="icon-btn" @click="close" aria-label="Close">✕</button>
      </header>

      <div class="dialog-body">
        <div v-if="!isEdit" class="coords-summary">
          <span class="coords-label">Location:</span>
          <span class="coords-value">{{ coordsLabel }}</span>
        </div>

        <label class="field">
          <span class="field-label">Title *</span>
          <input
            v-model="title"
            type="text"
            maxlength="200"
            placeholder="e.g. Burglary at residential address"
            required
          />
        </label>

        <label class="field">
          <span class="field-label">Type *</span>
          <select v-model="eventType" required>
            <option value="" disabled>Choose a type…</option>
            <option v-for="type in eventTypes" :key="type" :value="type">
              {{ labelForEventType(type) }}
            </option>
          </select>
        </label>

        <label class="field">
          <span class="field-label">Description *</span>
          <textarea
            v-model="description"
            rows="3"
            maxlength="2000"
            placeholder="Free-text summary — witnesses, evidence, status…"
            required
          />
        </label>

        <label class="field">
          <span class="field-label">Address</span>
          <input
            v-model="address"
            type="text"
            maxlength="500"
            placeholder="e.g. Wenceslas Square 42, Prague"
          />
        </label>

        <div v-if="isEdit" class="field-row">
          <label class="field">
            <span class="field-label">Latitude</span>
            <input v-model="latitude" type="text" inputmode="decimal" placeholder="e.g. 50.08804" />
          </label>
          <label class="field">
            <span class="field-label">Longitude</span>
            <input v-model="longitude" type="text" inputmode="decimal" placeholder="e.g. 14.42076" />
          </label>
        </div>

        <div class="field-row occurred-row">
          <div class="field" role="group" aria-label="Occurred at">
            <span class="field-label">Occurred at *</span>
            <div class="occurred">
              <DateInput v-model="occurredDay" class="occurred-day" aria-label="Date the event occurred" required />
              <input
                v-model="occurredTime"
                class="occurred-time"
                type="text"
                inputmode="numeric"
                autocomplete="off"
                placeholder="hh:mm"
                maxlength="5"
                aria-label="Time the event occurred, 24 hours"
                required
              />
            </div>
          </div>

          <label class="field">
            <span class="field-label">Severity</span>
            <select v-model.number="severity">
              <option v-for="level in [1, 2, 3, 4, 5]" :key="level" :value="level">
                {{ level }} — {{ labelForSeverity(level) }}
              </option>
            </select>
            <span
              class="severity-swatch"
              :style="{ background: colorForSeverity(severity) }"
              :title="labelForSeverity(severity)"
            />
          </label>
        </div>

        <div v-if="conflict" class="form-conflict">
          <span>Someone changed this event in the meantime. Your changes were not saved.</span>
          <button class="btn ghost small" @click="loadLatest">Load latest version</button>
        </div>
        <div v-if="error" class="form-error">{{ error }}</div>
      </div>

      <footer class="dialog-footer">
        <button class="btn ghost" @click="close" :disabled="submitting">Cancel</button>
        <button class="btn primary" @click="submit" :disabled="submitting || conflict">
          {{ submitting ? 'Saving…' : isEdit ? 'Save' : 'Create event' }}
        </button>
      </footer>
    </div>
  </div>
</template>

<style scoped>
.dialog-backdrop {
  position: fixed;
  inset: 0;
  background: rgba(0, 0, 0, 0.55);
  display: flex;
  align-items: center;
  justify-content: center;
  z-index: 2000;
}

.dialog {
  width: min(520px, 92vw);
  max-height: 90vh;
  background: #1a1d27;
  border: 1px solid #2d3148;
  border-radius: 10px;
  box-shadow: 0 20px 60px rgba(0, 0, 0, 0.6);
  display: flex;
  flex-direction: column;
  color: #e2e8f0;
}

.dialog-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 16px 20px;
  border-bottom: 1px solid #2d3148;
}

.dialog-header h2 {
  font-size: 1rem;
  font-weight: 600;
  color: #a5b4fc;
  letter-spacing: 0.02em;
}

.icon-btn {
  background: transparent;
  border: none;
  color: #94a3b8;
  cursor: pointer;
  font-size: 1rem;
  padding: 4px 8px;
  border-radius: 4px;
}

.icon-btn:hover { background: #2d3148; color: #e2e8f0; }

.dialog-body {
  padding: 16px 20px;
  overflow-y: auto;
  display: flex;
  flex-direction: column;
  gap: 12px;
}

.coords-summary {
  background: #232735;
  border: 1px solid #2d3148;
  padding: 8px 12px;
  border-radius: 6px;
  font-size: 0.85rem;
  display: flex;
  gap: 8px;
}

.coords-label { color: #94a3b8; }
.coords-value { color: #e2e8f0; font-family: 'SF Mono', Menlo, monospace; }

.field {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0; /* two fields in a row must not run out of the dialog */
  position: relative;
}

.field-label {
  font-size: 0.8rem;
  color: #94a3b8;
  letter-spacing: 0.03em;
}

.field input,
.field textarea,
.field select {
  background: #0f1117;
  border: 1px solid #2d3148;
  color: #e2e8f0;
  padding: 8px 10px;
  border-radius: 6px;
  font: inherit;
  font-size: 0.9rem;
}

.field input:focus,
.field textarea:focus,
.field select:focus {
  outline: none;
  border-color: #6366f1;
}

.field textarea { resize: vertical; }

.field-row {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 12px;
}

.occurred-row { grid-template-columns: 3fr 2fr; }
.occurred { display: flex; gap: 8px; }
.occurred-day { flex: 1; font-size: 0.9rem; }
.occurred-day :deep(input[type='text']) { padding: 8px 0 8px 10px; border: none; background: transparent; }
.occurred .occurred-time { width: 5em; text-align: center; }

.severity-swatch {
  position: absolute;
  right: 10px;
  top: 32px;
  width: 14px;
  height: 14px;
  border-radius: 50%;
  border: 1px solid #0f172a;
  pointer-events: none;
}

.form-conflict {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
  background: rgba(146, 64, 14, 0.25);
  border: 1px solid #f59e0b;
  color: #fde68a;
  padding: 8px 12px;
  border-radius: 6px;
  font-size: 0.85rem;
}

.form-error {
  background: rgba(153, 27, 27, 0.25);
  border: 1px solid #ef4444;
  color: #fecaca;
  padding: 8px 12px;
  border-radius: 6px;
  font-size: 0.85rem;
  white-space: pre-line;
}

.dialog-footer {
  padding: 12px 20px;
  border-top: 1px solid #2d3148;
  display: flex;
  justify-content: flex-end;
  gap: 8px;
}

.btn {
  padding: 8px 14px;
  border-radius: 6px;
  border: 1px solid transparent;
  font-size: 0.85rem;
  cursor: pointer;
}

.btn.primary {
  background: #6366f1;
  color: white;
}

.btn.primary:hover:not(:disabled) { background: #4f46e5; }

.btn.ghost {
  background: transparent;
  border-color: #2d3148;
  color: #cbd5e1;
}

.btn.ghost:hover:not(:disabled) { background: #232735; }

.btn:disabled { opacity: 0.6; cursor: not-allowed; }
.btn.small { padding: 4px 10px; font-size: 0.8rem; }
</style>
