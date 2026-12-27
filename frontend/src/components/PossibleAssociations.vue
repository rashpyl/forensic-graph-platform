<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { storeToRefs } from 'pinia'

import { useAuthStore } from '@/stores/auth'
import { personsApi } from '@/services/personsApi'
import { formatApiError } from '@/services/apiError'
import {
  DEFAULT_CONFIDENCE,
  associationTypes,
  confidenceLevels,
  labelForAssociationType,
  labelForConfidence,
} from '@/composables/useAssociationType'
import type { AssociationType, LinkSuggestionDto } from '@/types/api'
import SuggestionExplanation from './SuggestionExplanation.vue'

/**
 * Suggested associates of one person, shown in the person's expanded row under the
 * recorded associations. The server computes them on every request (Adamic–Adar on
 * shared contacts among suspects, perpetrators and recorded associations); nothing
 * here is stored until an editor confirms a suggestion, which records an ordinary
 * association, or dismisses it, which hides the pair for everyone. Both are audited.
 * Everyone can read the suggestions; only editors act on them.
 */

const props = defineProps<{
  personId: string
  personName: string
  /** Bumped by the parent when the suggestions may be stale (associations changed). */
  refreshKey: number
}>()

const emit = defineEmits<{
  openPerson: [personId: string]
  /** A suggestion was confirmed: the associations of these persons changed. */
  confirmed: [personIds: string[]]
  /** A suggestion was dismissed or restored: the suggestions of these persons changed. */
  dismissed: [personIds: string[]]
}>()

const { canEdit } = storeToRefs(useAuthStore())

const items = ref<LinkSuggestionDto[]>([])
const isLoading = ref(false)
const loadError = ref<string | null>(null)
const actionError = ref<string | null>(null)

async function load(): Promise<void> {
  isLoading.value = true
  loadError.value = null
  try {
    items.value = await personsApi.listSuggestions(props.personId)
  } catch (err) {
    loadError.value = formatApiError(err)
  } finally {
    isLoading.value = false
  }
}

onMounted(load)
watch(() => props.refreshKey, load)

// ── Confirm: record an association, with the reasons in its note ───────────
const confirmingId = ref<string | null>(null)
const confirmType = ref<AssociationType>('other')
const confirmConfidence = ref(DEFAULT_CONFIDENCE)
const confirmNote = ref('')
const isSaving = ref(false)

function startConfirm(s: LinkSuggestionDto): void {
  dismissingId.value = null
  actionError.value = null
  confirmingId.value = s.personId
  confirmType.value = s.sharedOffenceEvents > 0 ? 'accomplice' : 'other'
  confirmConfidence.value = DEFAULT_CONFIDENCE
  const contacts = s.commonContacts.map((c) => c.personName).join(', ')
  confirmNote.value = contacts
    ? `Confirmed from a system suggestion (common contacts: ${contacts}).`
    : 'Confirmed from a system suggestion (offended together).'
}

async function confirm(): Promise<void> {
  const otherId = confirmingId.value
  if (!otherId) return
  isSaving.value = true
  actionError.value = null
  try {
    await personsApi.addAssociation(props.personId, {
      otherPersonId: otherId,
      type: confirmType.value,
      confidence: confirmConfidence.value,
      note: confirmNote.value.trim() || null,
    })
    confirmingId.value = null
    items.value = items.value.filter((s) => s.personId !== otherId)
    emit('confirmed', [props.personId, otherId])
  } catch (err) {
    actionError.value = formatApiError(err)
  } finally {
    isSaving.value = false
  }
}

// ── Dismiss, with undo ─────────────────────────────────────────────────────
const dismissingId = ref<string | null>(null)
const dismissReason = ref('')
/** The last dismissed suggestion, so a mistake can be undone right away. */
const lastDismissed = ref<LinkSuggestionDto | null>(null)

function startDismiss(s: LinkSuggestionDto): void {
  confirmingId.value = null
  actionError.value = null
  dismissingId.value = s.personId
  dismissReason.value = ''
}

async function dismiss(): Promise<void> {
  const otherId = dismissingId.value
  if (!otherId) return
  isSaving.value = true
  actionError.value = null
  try {
    await personsApi.dismissSuggestion(props.personId, otherId, dismissReason.value.trim() || null)
    lastDismissed.value = items.value.find((s) => s.personId === otherId) ?? null
    dismissingId.value = null
    items.value = items.value.filter((s) => s.personId !== otherId)
    emit('dismissed', [otherId])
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
  actionError.value = null
  try {
    await personsApi.restoreSuggestion(props.personId, s.personId)
    lastDismissed.value = null
    await load()
    emit('dismissed', [s.personId])
  } catch (err) {
    actionError.value = formatApiError(err)
  } finally {
    isSaving.value = false
  }
}
</script>

<template>
  <section class="possible">
    <h3 class="block-title">
      Possible associations
      <span class="hypothesis">Suggested by the system</span>
    </h3>
    <p class="hint">
      Hypotheses from shared contacts: recorded associations and events where both persons were
      suspects or perpetrators. Not evidence — check before confirming.
    </p>

    <div v-if="isLoading && !items.length" class="muted">Looking for possible associations…</div>
    <div v-else-if="loadError" class="error-text">{{ loadError }}</div>
    <div v-else-if="!items.length" class="muted">No suggestions.</div>

    <ul v-if="items.length" class="list">
      <li v-for="s in items" :key="s.personId" class="item">
        <div class="head">
          <button class="link-btn" @click="emit('openPerson', s.personId)">{{ s.personName }}</button>
          <span v-if="canEdit && confirmingId !== s.personId && dismissingId !== s.personId" class="row-actions">
            <button class="btn small" @click="startConfirm(s)">Confirm…</button>
            <button class="btn small ghost" @click="startDismiss(s)">Dismiss…</button>
          </span>
        </div>
        <SuggestionExplanation :suggestion="s" :person-name="personName" />

        <form v-if="confirmingId === s.personId" class="inline-form" @submit.prevent="confirm">
          <span class="form-title">Record an association with {{ s.personName }}</span>
          <div class="form-row">
            <select v-model="confirmType" aria-label="Association type">
              <option v-for="t in associationTypes" :key="t" :value="t">{{ labelForAssociationType(t) }}</option>
            </select>
            <select v-model.number="confirmConfidence" aria-label="Confidence">
              <option v-for="c in confidenceLevels" :key="c" :value="c">{{ c }} — {{ labelForConfidence(c) }}</option>
            </select>
          </div>
          <textarea v-model="confirmNote" rows="2" maxlength="500" aria-label="Note" />
          <div class="form-actions">
            <button type="submit" class="btn small primary" :disabled="isSaving">
              {{ isSaving ? 'Saving…' : 'Record association' }}
            </button>
            <button type="button" class="btn small" :disabled="isSaving" @click="confirmingId = null">Cancel</button>
          </div>
        </form>

        <form v-if="dismissingId === s.personId" class="inline-form" @submit.prevent="dismiss">
          <span class="form-title">Dismiss this suggestion? It will not be suggested again.</span>
          <input
            v-model="dismissReason"
            type="text"
            maxlength="500"
            placeholder="Reason (optional), e.g. different person with the same name"
            aria-label="Reason"
          />
          <div class="form-actions">
            <button type="submit" class="btn small danger" :disabled="isSaving">
              {{ isSaving ? 'Dismissing…' : 'Dismiss' }}
            </button>
            <button type="button" class="btn small" :disabled="isSaving" @click="dismissingId = null">Cancel</button>
          </div>
        </form>
      </li>
    </ul>

    <div v-if="lastDismissed" class="undo">
      <span>Dismissed: {{ lastDismissed.personName }}.</span>
      <button class="btn small" :disabled="isSaving" @click="undoDismiss">Undo</button>
      <button class="icon-btn" aria-label="Close" @click="lastDismissed = null">✕</button>
    </div>
    <div v-if="actionError" class="error-text">{{ actionError }}</div>
  </section>
</template>

<style scoped>
.possible {
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.block-title {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 0.75rem;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  color: #f9a8d4;
  font-weight: 600;
  margin: 0;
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

.hint {
  margin: 0;
  color: #94a3b8;
  font-size: 0.75rem;
}

.muted { color: #94a3b8; font-style: italic; font-size: 0.85rem; }
.error-text { color: #fca5a5; font-size: 0.8rem; white-space: pre-line; }

.list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 6px;
}

/* Dashed like predicted links in the graph: a hypothesis, not a recorded association. */
.item {
  background: #1f2230;
  border: 1px dashed #6b3a5b;
  border-radius: 6px;
  padding: 8px 10px;
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.head {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 10px;
}

.link-btn {
  background: none;
  border: none;
  padding: 0;
  color: #f1f5f9;
  font: inherit;
  font-weight: 600;
  cursor: pointer;
}

.link-btn:hover { color: #f9a8d4; text-decoration: underline; }

.row-actions {
  margin-left: auto;
  display: inline-flex;
  gap: 6px;
}

.inline-form {
  display: flex;
  flex-direction: column;
  gap: 6px;
  max-width: 520px;
}

.form-title { font-size: 0.8rem; color: #cbd5e1; font-weight: 600; }

.form-row { display: flex; gap: 6px; }
.form-row select { flex: 1; }

.form-actions { display: flex; gap: 6px; }

input,
select,
textarea {
  background: #0f1117;
  border: 1px solid #2d3148;
  color: #e2e8f0;
  padding: 6px 8px;
  border-radius: 6px;
  font: inherit;
  font-size: 0.85rem;
}

textarea { resize: vertical; }

input:focus,
select:focus,
textarea:focus {
  outline: none;
  border-color: #6366f1;
}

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

.icon-btn {
  background: transparent;
  border: 1px solid #2d3148;
  color: #94a3b8;
  cursor: pointer;
  width: 26px;
  height: 26px;
  border-radius: 4px;
  font-size: 0.75rem;
}

.icon-btn:hover { background: #2d3148; color: #e2e8f0; }

.btn {
  padding: 6px 12px;
  border-radius: 6px;
  border: 1px solid #2d3148;
  background: #232735;
  color: #e2e8f0;
  font-size: 0.85rem;
  cursor: pointer;
}

.btn.small { padding: 4px 10px; font-size: 0.8rem; }
.btn.ghost { background: transparent; }
.btn:disabled { opacity: 0.5; cursor: not-allowed; }
.btn.primary { background: #6366f1; border-color: #6366f1; color: white; }
.btn.primary:hover:not(:disabled) { background: #4f46e5; }
.btn.danger { background: #dc2626; border-color: #b91c1c; color: white; }
.btn.danger:hover:not(:disabled) { background: #b91c1c; }
</style>
