<script setup lang="ts">
import { ref, watch } from 'vue'
import { storeToRefs } from 'pinia'

import { useAuthStore } from '@/stores/auth'
import { useEventsStore } from '@/stores/events'
import { eventsApi } from '@/services/eventsApi'
import { formatApiError } from '@/services/apiError'
import { formatDateEU, formatDateTimeEU } from '@/composables/useDateTime'
import { labelForEventType } from '@/composables/useEventType'
import type { EventSuggestionDto, EventSuggestionRunDto } from '@/types/api'
import EventSuggestionReasons from './EventSuggestionReasons.vue'

/**
 * Possibly related events: the event-link model's best suggestions for one event, with
 * reasons. The model runs as a batch job, so the block says when it last ran. Nothing is
 * stored until an editor confirms a suggestion (an ordinary event link) or dismisses it
 * (the pair is not shown again, for anyone); both are audited.
 */
const props = defineProps<{
  eventId: string
  /** Bumped by the parent when the event's links change. */
  refreshKey: number
}>()

const emit = defineEmits<{ openEvent: [eventId: string] }>()

const { canEdit } = storeToRefs(useAuthStore())
const eventsStore = useEventsStore()

const items = ref<EventSuggestionDto[]>([])
const run = ref<EventSuggestionRunDto | null>(null)
const isLoading = ref(false)
const loadError = ref<string | null>(null)
const actionError = ref<string | null>(null)
const isSaving = ref(false)

async function load(): Promise<void> {
  isLoading.value = true
  loadError.value = null
  try {
    const result = await eventsApi.suggestions(props.eventId)
    items.value = result.suggestions
    run.value = result.run
  } catch (err) {
    loadError.value = formatApiError(err)
  } finally {
    isLoading.value = false
  }
}

watch(() => [props.eventId, props.refreshKey], load, { immediate: true })

// ── Confirm: an ordinary link, with the reasons in its note ────────────────
const confirmingId = ref<string | null>(null)
const confirmNote = ref('')

function startConfirm(s: EventSuggestionDto): void {
  dismissingId.value = null
  actionError.value = null
  confirmingId.value = s.eventId
  const reasons = s.factors.filter((f) => f.effect > 0).map((f) => f.text).slice(0, 3).join('; ')
  confirmNote.value = `Confirmed from a system suggestion (${reasons}).`.slice(0, 500)
}

async function confirm(): Promise<void> {
  const otherId = confirmingId.value
  if (!otherId) return
  isSaving.value = true
  actionError.value = null
  try {
    await eventsStore.linkEvent(props.eventId, otherId, confirmNote.value.trim() || null)
    confirmingId.value = null
    items.value = items.value.filter((s) => s.eventId !== otherId)
  } catch (err) {
    actionError.value = formatApiError(err)
  } finally {
    isSaving.value = false
  }
}

// ── Dismiss, with undo ─────────────────────────────────────────────────────
const dismissingId = ref<string | null>(null)
const dismissReason = ref('')
const lastDismissed = ref<EventSuggestionDto | null>(null)

function startDismiss(s: EventSuggestionDto): void {
  confirmingId.value = null
  actionError.value = null
  dismissingId.value = s.eventId
  dismissReason.value = ''
}

async function dismiss(): Promise<void> {
  const otherId = dismissingId.value
  if (!otherId) return
  isSaving.value = true
  actionError.value = null
  try {
    await eventsApi.dismissSuggestion(props.eventId, otherId, dismissReason.value.trim() || null)
    lastDismissed.value = items.value.find((s) => s.eventId === otherId) ?? null
    dismissingId.value = null
    items.value = items.value.filter((s) => s.eventId !== otherId)
  } catch (err) {
    actionError.value = formatApiError(err)
  } finally {
    isSaving.value = false
  }
}

async function undoDismiss(): Promise<void> {
  const s = lastDismissed.value
  if (!s) return
  isSaving.value = true
  try {
    await eventsApi.restoreSuggestion(props.eventId, s.eventId)
    lastDismissed.value = null
    await load()
  } catch (err) {
    actionError.value = formatApiError(err)
  } finally {
    isSaving.value = false
  }
}
</script>

<template>
  <section class="panel-section related">
    <h3 class="section-title">
      Possibly related events
      <span class="hypothesis">Suggested by the system</span>
    </h3>
    <p class="hint">
      Events that may belong together although they share no person: close in place and
      time, a typical combination of types, or the same car, item or place in the description.
      Not evidence — check before linking.
    </p>

    <div v-if="isLoading && !items.length" class="muted">Looking for related events…</div>
    <div v-else-if="loadError" class="form-error small">{{ loadError }}</div>
    <div v-else-if="!run" class="muted">The model has not run on this database yet. It runs separately, not on a click; ask the administrator.</div>
    <div v-else-if="!items.length" class="muted">No suggestions.</div>

    <ul v-if="items.length" class="list">
      <li v-for="s in items" :key="s.eventId" class="item">
        <button class="link-btn" @click="emit('openEvent', s.eventId)">{{ s.title }}</button>
        <span class="meta">{{ labelForEventType(s.eventType) }} · {{ formatDateEU(s.occurredAt) }}<template v-if="s.address"> · {{ s.address }}</template></span>
        <EventSuggestionReasons :probability="s.probability" :factors="s.factors" :shared-words="s.sharedWords" />

        <div v-if="canEdit && confirmingId !== s.eventId && dismissingId !== s.eventId" class="actions">
          <button class="btn small" @click="startConfirm(s)">Link…</button>
          <button class="btn small ghost" @click="startDismiss(s)">Dismiss…</button>
        </div>

        <form v-if="confirmingId === s.eventId" class="inline-form" @submit.prevent="confirm">
          <textarea v-model="confirmNote" rows="2" maxlength="500" aria-label="Note" />
          <div class="actions">
            <button type="submit" class="btn small primary" :disabled="isSaving">{{ isSaving ? '…' : 'Link events' }}</button>
            <button type="button" class="btn small" :disabled="isSaving" @click="confirmingId = null">Cancel</button>
          </div>
        </form>

        <form v-if="dismissingId === s.eventId" class="inline-form" @submit.prevent="dismiss">
          <input v-model="dismissReason" type="text" maxlength="500" placeholder="Reason (optional), e.g. different plate" aria-label="Reason" />
          <div class="actions">
            <button type="submit" class="btn small danger" :disabled="isSaving">{{ isSaving ? '…' : 'Dismiss' }}</button>
            <button type="button" class="btn small" :disabled="isSaving" @click="dismissingId = null">Cancel</button>
          </div>
        </form>
      </li>
    </ul>

    <div v-if="lastDismissed" class="undo">
      <span>Dismissed: {{ lastDismissed.title }}.</span>
      <button class="btn small" :disabled="isSaving" @click="undoDismiss">Undo</button>
      <button class="icon-btn small" aria-label="Close" @click="lastDismissed = null">✕</button>
    </div>
    <div v-if="actionError" class="form-error small">{{ actionError }}</div>
    <p v-if="run" class="run">
      Model run {{ formatDateTimeEU(run.computedAt) }} · learned from {{ run.trainingLinks }} recorded links
    </p>
  </section>
</template>

<style scoped>
.related { display: flex; flex-direction: column; gap: 8px; }

.section-title {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 0.8rem;
  color: #f9a8d4;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  margin: 0;
  font-weight: 600;
}

.hypothesis {
  padding: 1px 8px;
  border: 1px dashed #f472b6;
  border-radius: 12px;
  color: #f9a8d4;
  font-size: 0.7rem;
  text-transform: none;
  letter-spacing: 0;
  font-weight: 500;
}

.hint { margin: 0; color: #94a3b8; font-size: 0.75rem; }
.muted { color: #94a3b8; font-style: italic; font-size: 0.85rem; }
.run { margin: 0; color: #64748b; font-size: 0.72rem; }
.form-error { color: #fca5a5; font-size: 0.8rem; }

.list { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 6px; }

/* Dashed like predicted links in the graph: a hypothesis, not a recorded link. */
.item {
  background: #1f2230;
  border: 1px dashed #6b3a5b;
  border-radius: 6px;
  padding: 8px 10px;
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.link-btn {
  background: none;
  border: none;
  padding: 0;
  color: #f1f5f9;
  font: inherit;
  font-weight: 600;
  text-align: left;
  cursor: pointer;
}

.link-btn:hover { color: #f9a8d4; text-decoration: underline; }
.meta { color: #94a3b8; font-size: 0.75rem; }

.actions { display: flex; gap: 6px; }
.inline-form { display: flex; flex-direction: column; gap: 6px; }

input, textarea {
  background: #0f1117;
  border: 1px solid #2d3148;
  color: #e2e8f0;
  padding: 6px 8px;
  border-radius: 6px;
  font: inherit;
  font-size: 0.85rem;
}

textarea { resize: vertical; }

.undo {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 0.8rem;
  color: #cbd5e1;
  padding: 6px 8px;
  border: 1px solid #2d3148;
  border-radius: 6px;
}

.btn {
  padding: 4px 10px;
  border-radius: 6px;
  border: 1px solid #2d3148;
  background: #232735;
  color: #e2e8f0;
  font-size: 0.8rem;
  cursor: pointer;
}

.btn.ghost { background: transparent; }
.btn:disabled { opacity: 0.5; cursor: not-allowed; }
.btn.primary { background: #6366f1; border-color: #6366f1; color: white; }
.btn.danger { background: #dc2626; border-color: #b91c1c; color: white; }

.icon-btn {
  background: transparent;
  border: 1px solid #2d3148;
  color: #94a3b8;
  cursor: pointer;
  width: 24px;
  height: 24px;
  border-radius: 4px;
  font-size: 0.75rem;
}
</style>
