<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { storeToRefs } from 'pinia'

import { useAuthStore } from '@/stores/auth'
import { usePersonsStore } from '@/stores/persons'
import { personsApi } from '@/services/personsApi'
import { formatApiError, isConflict } from '@/services/apiError'
import {
  DEFAULT_CONFIDENCE,
  associationTypes,
  confidenceLevels,
  labelForAssociationType,
  labelForConfidence,
} from '@/composables/useAssociationType'
import { formatDateEU, formatDateTimeEU } from '@/composables/useDateTime'
import type { AssociationType, PersonAssociationDto, PersonDto } from '@/types/api'

/**
 * Known associations of one person, shown in the person's expanded row.
 * Everyone can read the list; editors can add, edit inline and remove.
 * Associations are undirected, so every change also affects the other
 * person's list: the parent is told via <c>changed</c> to refresh it.
 */

const props = defineProps<{
  personId: string
  /** Bumped by the parent when this list may be stale (e.g. edited from the other side). */
  refreshKey: number
}>()

const emit = defineEmits<{
  /** The user clicked the name of an associated person. */
  openPerson: [personId: string]
  /** Associations of these persons changed and their lists should be reloaded. */
  changed: [personIds: string[]]
}>()

const personsStore = usePersonsStore()
const { canEdit } = storeToRefs(useAuthStore())

const items = ref<PersonAssociationDto[]>([])
const isLoading = ref(false)
const loadError = ref<string | null>(null)

async function load(): Promise<void> {
  isLoading.value = true
  loadError.value = null
  try {
    items.value = await personsApi.listAssociations(props.personId)
  } catch (err) {
    loadError.value = formatApiError(err)
  } finally {
    isLoading.value = false
  }
}

onMounted(load)
watch(() => props.refreshKey, load)

// ── Inline edit ────────────────────────────────────────────────────────────
const editingId = ref<string | null>(null)
const editType = ref<AssociationType>('other')
const editConfidence = ref(DEFAULT_CONFIDENCE)
const editNote = ref('')
const editVersion = ref(0)
const editError = ref<string | null>(null)
const editConflict = ref(false)
const isSaving = ref(false)

function fillEditForm(a: PersonAssociationDto): void {
  editType.value = a.type
  editConfidence.value = a.confidence
  editNote.value = a.note ?? ''
  editVersion.value = a.version
}

function startEdit(a: PersonAssociationDto): void {
  confirmingDeleteId.value = null
  editingId.value = a.otherPersonId
  editError.value = null
  editConflict.value = false
  fillEditForm(a)
}

function cancelEdit(): void {
  editingId.value = null
  editError.value = null
  editConflict.value = false
}

async function saveEdit(): Promise<void> {
  const otherId = editingId.value
  if (!otherId) return
  isSaving.value = true
  editError.value = null
  editConflict.value = false
  try {
    await personsApi.updateAssociation(props.personId, otherId, {
      type: editType.value,
      confidence: editConfidence.value,
      note: editNote.value.trim() || null,
      version: editVersion.value,
    })
    editingId.value = null
    await load()
    emit('changed', [otherId])
  } catch (err) {
    if (isConflict(err)) {
      editConflict.value = true
    } else {
      editError.value = formatApiError(err)
    }
  } finally {
    isSaving.value = false
  }
}

/** After a 409: reload the list and restart the edit from the current server state. */
async function loadLatest(): Promise<void> {
  const otherId = editingId.value
  await load()
  const latest = items.value.find((a) => a.otherPersonId === otherId)
  editConflict.value = false
  if (latest) {
    fillEditForm(latest)
  } else {
    editingId.value = null
    actionError.value = 'This association has been removed in the meantime.'
  }
}

// ── Delete with inline confirmation ────────────────────────────────────────
const confirmingDeleteId = ref<string | null>(null)
const isDeleting = ref(false)
const actionError = ref<string | null>(null)

function askDelete(a: PersonAssociationDto): void {
  cancelEdit()
  actionError.value = null
  confirmingDeleteId.value = a.otherPersonId
}

async function confirmDelete(): Promise<void> {
  const otherId = confirmingDeleteId.value
  if (!otherId) return
  isDeleting.value = true
  actionError.value = null
  try {
    await personsApi.removeAssociation(props.personId, otherId)
    confirmingDeleteId.value = null
    items.value = items.value.filter((a) => a.otherPersonId !== otherId)
    emit('changed', [otherId])
  } catch (err) {
    actionError.value = formatApiError(err)
  } finally {
    isDeleting.value = false
  }
}

// ── Add form ───────────────────────────────────────────────────────────────
const query = ref('')
const suggestions = ref<PersonDto[]>([])
const picked = ref<PersonDto | null>(null)
const newType = ref<AssociationType>('other')
const newConfidence = ref(DEFAULT_CONFIDENCE)
const newNote = ref('')
const isAdding = ref(false)
const addError = ref<string | null>(null)
let searchTimer: ReturnType<typeof setTimeout> | null = null

const associatedIds = computed(() => new Set(items.value.map((a) => a.otherPersonId)))

watch(query, (q) => {
  if (picked.value && q === fullName(picked.value)) return
  picked.value = null
  if (searchTimer) clearTimeout(searchTimer)
  if (!q.trim()) {
    suggestions.value = []
    return
  }
  searchTimer = setTimeout(async () => {
    try {
      const found = await personsStore.search(q.trim())
      // Neither the person itself nor someone already associated can be picked.
      suggestions.value = found.filter(
        (p) => p.id !== props.personId && !associatedIds.value.has(p.id),
      )
    } catch {
      suggestions.value = []
    }
  }, 200)
})

onBeforeUnmount(() => {
  if (searchTimer) clearTimeout(searchTimer)
})

function fullName(p: PersonDto): string {
  return `${p.firstName} ${p.lastName}`
}

function pick(p: PersonDto): void {
  picked.value = p
  query.value = fullName(p)
  suggestions.value = []
}

async function add(): Promise<void> {
  const other = picked.value
  if (!other) return
  isAdding.value = true
  addError.value = null
  try {
    await personsApi.addAssociation(props.personId, {
      otherPersonId: other.id,
      type: newType.value,
      confidence: newConfidence.value,
      note: newNote.value.trim() || null,
    })
    query.value = ''
    picked.value = null
    newType.value = 'other'
    newConfidence.value = DEFAULT_CONFIDENCE
    newNote.value = ''
    await load()
    emit('changed', [other.id])
  } catch (err) {
    addError.value = formatApiError(err)
  } finally {
    isAdding.value = false
  }
}
</script>

<template>
  <section class="associations">
    <h3 class="block-title">Associations</h3>

    <div v-if="isLoading && !items.length" class="muted">Loading associations…</div>
    <div v-else-if="loadError" class="error-text">{{ loadError }}</div>
    <div v-else-if="!items.length" class="muted">No known associations.</div>

    <ul v-if="items.length" class="assoc-list">
      <li v-for="a in items" :key="a.otherPersonId" class="assoc-item">
        <template v-if="editingId === a.otherPersonId">
          <div class="assoc-head">
            <button class="link-btn" @click="emit('openPerson', a.otherPersonId)">
              {{ a.otherPersonName }}
            </button>
          </div>
          <div class="form-row">
            <select v-model="editType" aria-label="Association type">
              <option v-for="t in associationTypes" :key="t" :value="t">
                {{ labelForAssociationType(t) }}
              </option>
            </select>
            <select v-model.number="editConfidence" aria-label="Confidence">
              <option v-for="c in confidenceLevels" :key="c" :value="c">
                {{ c }} — {{ labelForConfidence(c) }}
              </option>
            </select>
          </div>
          <textarea
            v-model="editNote"
            rows="2"
            maxlength="500"
            placeholder="Note (optional)"
            aria-label="Note"
          />
          <div v-if="editConflict" class="conflict">
            <span>Someone changed this association in the meantime.</span>
            <button class="btn small" @click="loadLatest">Load latest version</button>
          </div>
          <div v-if="editError" class="error-text">{{ editError }}</div>
          <div class="form-actions">
            <button class="btn small primary" :disabled="isSaving || editConflict" @click="saveEdit">
              {{ isSaving ? 'Saving…' : 'Save' }}
            </button>
            <button class="btn small" :disabled="isSaving" @click="cancelEdit">Cancel</button>
          </div>
        </template>

        <template v-else>
          <div class="assoc-head">
            <button class="link-btn" @click="emit('openPerson', a.otherPersonId)">
              {{ a.otherPersonName }}
            </button>
            <span class="type-chip">{{ labelForAssociationType(a.type) }}</span>
            <span class="confidence" :title="`Confidence ${a.confidence} of 5`">
              <span
                v-for="c in confidenceLevels"
                :key="c"
                class="dot"
                :class="{ filled: c <= a.confidence }"
              />
              <span class="confidence-label">{{ labelForConfidence(a.confidence) }}</span>
            </span>
            <span
              class="date"
              :title="`Added ${formatDateTimeEU(a.createdAt)}, last changed ${formatDateTimeEU(a.updatedAt)}`"
            >
              {{ formatDateEU(a.createdAt) }}
            </span>
            <span v-if="canEdit" class="row-actions">
              <button class="icon-btn" title="Edit association" @click="startEdit(a)">✎</button>
              <button class="icon-btn danger" title="Remove association" @click="askDelete(a)">✕</button>
            </span>
          </div>
          <p v-if="a.note" class="note">{{ a.note }}</p>
          <div v-if="confirmingDeleteId === a.otherPersonId" class="confirm">
            <span>Remove the association with {{ a.otherPersonName }}?</span>
            <button class="btn small danger" :disabled="isDeleting" @click="confirmDelete">
              {{ isDeleting ? 'Removing…' : 'Remove' }}
            </button>
            <button class="btn small" :disabled="isDeleting" @click="confirmingDeleteId = null">
              Cancel
            </button>
          </div>
        </template>
      </li>
    </ul>

    <div v-if="actionError" class="error-text">{{ actionError }}</div>

    <form v-if="canEdit" class="add-form" @submit.prevent="add">
      <h4 class="form-title">Add association</h4>
      <input
        v-model="query"
        type="text"
        placeholder="Search person by name…"
        autocomplete="off"
        aria-label="Person"
      />
      <ul v-if="suggestions.length && !picked" class="suggestions">
        <li v-for="s in suggestions" :key="s.id">
          <button type="button" class="suggestion" @click="pick(s)">
            {{ fullName(s) }}
            <span v-if="s.citizenships.length" class="hint">{{ s.citizenships.join(', ') }}</span>
          </button>
        </li>
      </ul>
      <div class="form-row">
        <select v-model="newType" aria-label="Association type">
          <option v-for="t in associationTypes" :key="t" :value="t">
            {{ labelForAssociationType(t) }}
          </option>
        </select>
        <select v-model.number="newConfidence" aria-label="Confidence">
          <option v-for="c in confidenceLevels" :key="c" :value="c">
            {{ c }} — {{ labelForConfidence(c) }}
          </option>
        </select>
      </div>
      <textarea v-model="newNote" rows="2" maxlength="500" placeholder="Note (optional)" aria-label="Note" />
      <div v-if="addError" class="error-text">{{ addError }}</div>
      <div class="form-actions">
        <button type="submit" class="btn small primary" :disabled="isAdding || !picked">
          {{ isAdding ? 'Adding…' : 'Add' }}
        </button>
      </div>
    </form>
  </section>
</template>

<style scoped>
.associations {
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.block-title {
  font-size: 0.75rem;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  color: #a5b4fc;
  font-weight: 600;
  margin: 0;
}

.form-title {
  font-size: 0.8rem;
  color: #cbd5e1;
  font-weight: 600;
  margin: 0;
}

.muted { color: #94a3b8; font-style: italic; font-size: 0.85rem; }
.error-text { color: #fca5a5; font-size: 0.8rem; white-space: pre-line; }

.assoc-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.assoc-item {
  background: #232735;
  border: 1px solid #2d3148;
  border-radius: 6px;
  padding: 8px 10px;
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.assoc-head {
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

.link-btn:hover { color: #a5b4fc; text-decoration: underline; }

.type-chip {
  padding: 2px 8px;
  border-radius: 12px;
  background: #312e81;
  color: #c7d2fe;
  font-size: 0.75rem;
}

.confidence {
  display: inline-flex;
  align-items: center;
  gap: 3px;
}

.dot {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  border: 1px solid #6366f1;
}

.dot.filled { background: #6366f1; }

.confidence-label {
  margin-left: 4px;
  color: #cbd5e1;
  font-size: 0.75rem;
}

.date { color: #94a3b8; font-size: 0.75rem; }

.row-actions {
  margin-left: auto;
  display: inline-flex;
  gap: 4px;
}

.note {
  margin: 0;
  color: #cbd5e1;
  font-size: 0.8rem;
  white-space: pre-line;
}

.confirm,
.conflict {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
  font-size: 0.8rem;
  padding: 6px 8px;
  border-radius: 6px;
}

.confirm {
  background: rgba(153, 27, 27, 0.25);
  border: 1px solid #ef4444;
  color: #fecaca;
}

.conflict {
  background: rgba(146, 64, 14, 0.25);
  border: 1px solid #f59e0b;
  color: #fde68a;
}

.add-form {
  display: flex;
  flex-direction: column;
  gap: 6px;
  margin-top: 6px;
  max-width: 520px;
}

.form-row {
  display: flex;
  gap: 6px;
}

.form-row select { flex: 1; }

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

.suggestions {
  list-style: none;
  margin: 0;
  padding: 4px 0;
  background: #232735;
  border: 1px solid #2d3148;
  border-radius: 6px;
  max-height: 180px;
  overflow-y: auto;
}

.suggestion {
  display: block;
  width: 100%;
  text-align: left;
  background: none;
  border: none;
  color: #e2e8f0;
  padding: 6px 10px;
  font: inherit;
  font-size: 0.85rem;
  cursor: pointer;
}

.suggestion:hover { background: #2d3148; }
.hint { color: #94a3b8; font-size: 0.75rem; margin-left: 4px; }

.form-actions {
  display: flex;
  gap: 6px;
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

.icon-btn.danger:hover {
  background: #7f1d1d;
  color: #fecaca;
  border-color: #ef4444;
}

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
.btn:disabled { opacity: 0.5; cursor: not-allowed; }
.btn.primary { background: #6366f1; border-color: #6366f1; color: white; }
.btn.primary:hover:not(:disabled) { background: #4f46e5; }
.btn.danger { background: #dc2626; border-color: #b91c1c; color: white; }
.btn.danger:hover:not(:disabled) { background: #b91c1c; }
</style>
