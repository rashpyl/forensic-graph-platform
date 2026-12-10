<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { storeToRefs } from 'pinia'

import { usePersonsStore } from '@/stores/persons'
import { useUiStore } from '@/stores/ui'
import { personsApi } from '@/services/personsApi'
import { formatApiError, isConflict } from '@/services/apiError'
import type { PersonDto, PersonWriteDto } from '@/types/api'

/**
 * Modal form for creating or editing a person. Multi-value fields (citizenships,
 * passport numbers, phones) use an inline chip input: type a value, press Enter or
 * comma to commit it, click a chip's × to remove. Passports and phones are capped
 * at {@link MAX_ENTRIES}, as on the server.
 *
 * Edit mode (<c>ui.editingPerson</c> is set) prefills the form and PUTs with the
 * version it was loaded with; on 409 the user can reload the latest version.
 *
 * Backend validation errors surface inline via <see cref="formatApiError"/>.
 */

const uiStore = useUiStore()
const personsStore = usePersonsStore()
const { isNewPersonDialogOpen, editingPerson } = storeToRefs(uiStore)

const MAX_ENTRIES = 10

const firstName = ref('')
const lastName = ref('')
const citizenships = ref<string[]>([])
const passportNumbers = ref<string[]>([])
const phones = ref<string[]>([])
const physicalDescription = ref('')
const version = ref<number | undefined>(undefined)
const submitting = ref(false)
const error = ref<string | null>(null)
const conflict = ref(false)

const isEdit = computed(() => editingPerson.value !== null)

const citizenshipDraft = ref('')
const passportDraft = ref('')
const phoneDraft = ref('')

function reset() {
  firstName.value = ''
  lastName.value = ''
  citizenships.value = []
  passportNumbers.value = []
  phones.value = []
  physicalDescription.value = ''
  citizenshipDraft.value = ''
  passportDraft.value = ''
  phoneDraft.value = ''
  version.value = undefined
  error.value = null
  conflict.value = false
  submitting.value = false
}

function fillFrom(person: PersonDto) {
  firstName.value = person.firstName
  lastName.value = person.lastName
  citizenships.value = [...person.citizenships]
  passportNumbers.value = [...person.passportNumbers]
  phones.value = [...person.phones]
  physicalDescription.value = person.physicalDescription ?? ''
  version.value = person.version
}

watch(isNewPersonDialogOpen, (open) => {
  if (!open) return
  reset()
  if (editingPerson.value) fillFrom(editingPerson.value)
})

function close() {
  uiStore.closeNewPersonDialog()
}

/** Adds the draft as a chip; returns false (and keeps the draft) when the list is full. */
function pushChip(target: string[], draft: string, max = Infinity): boolean {
  const trimmed = draft.trim()
  if (!trimmed || target.includes(trimmed)) return true
  if (target.length >= max) {
    error.value = `At most ${max} values are allowed in one list.`
    return false
  }
  target.push(trimmed)
  return true
}

// Pasted lists ("A123, B456") become separate chips instead of one long value.
function handleChipPaste(e: ClipboardEvent, target: string[], max = Infinity) {
  const text = e.clipboardData?.getData('text') ?? ''
  if (!/[,\n]/.test(text)) return
  e.preventDefault()
  for (const part of text.split(/[,\n]/)) {
    pushChip(target, part, max)
  }
}

function handleCitizenshipKeydown(e: KeyboardEvent) {
  if (e.key === 'Enter' || e.key === ',') {
    e.preventDefault()
    pushChip(citizenships.value, citizenshipDraft.value)
    citizenshipDraft.value = ''
  } else if (e.key === 'Backspace' && !citizenshipDraft.value && citizenships.value.length) {
    citizenships.value.pop()
  }
}

function handlePassportKeydown(e: KeyboardEvent) {
  if (e.key === 'Enter' || e.key === ',') {
    e.preventDefault()
    if (pushChip(passportNumbers.value, passportDraft.value, MAX_ENTRIES)) passportDraft.value = ''
  } else if (e.key === 'Backspace' && !passportDraft.value && passportNumbers.value.length) {
    passportNumbers.value.pop()
  }
}

function handlePhoneKeydown(e: KeyboardEvent) {
  if (e.key === 'Enter' || e.key === ',') {
    e.preventDefault()
    if (pushChip(phones.value, phoneDraft.value, MAX_ENTRIES)) phoneDraft.value = ''
  } else if (e.key === 'Backspace' && !phoneDraft.value && phones.value.length) {
    phones.value.pop()
  }
}

function removeCitizenship(index: number) {
  citizenships.value.splice(index, 1)
}

function removePassport(index: number) {
  passportNumbers.value.splice(index, 1)
}

function removePhone(index: number) {
  phones.value.splice(index, 1)
}

async function submit() {
  error.value = null
  conflict.value = false
  if (!firstName.value.trim() || !lastName.value.trim()) {
    error.value = 'First name and last name are required.'
    return
  }

  // Commit any half-typed chip drafts before submitting.
  const flushed = [
    pushChip(citizenships.value, citizenshipDraft.value),
    pushChip(passportNumbers.value, passportDraft.value, MAX_ENTRIES),
    pushChip(phones.value, phoneDraft.value, MAX_ENTRIES),
  ]
  if (flushed.includes(false)) return
  citizenshipDraft.value = ''
  passportDraft.value = ''
  phoneDraft.value = ''

  const body: PersonWriteDto = {
    firstName: firstName.value.trim(),
    lastName: lastName.value.trim(),
    citizenships: [...citizenships.value],
    passportNumbers: [...passportNumbers.value],
    phones: [...phones.value],
    physicalDescription: physicalDescription.value.trim() || null,
  }

  submitting.value = true
  try {
    if (editingPerson.value) {
      await personsStore.update(editingPerson.value.id, { ...body, version: version.value })
    } else {
      await personsStore.create(body)
    }
    close()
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
  if (!editingPerson.value) return
  error.value = null
  try {
    const latest = await personsApi.get(editingPerson.value.id)
    editingPerson.value = latest
    fillFrom(latest)
    conflict.value = false
  } catch (err) {
    error.value = formatApiError(err)
  }
}
</script>

<template>
  <div v-if="isNewPersonDialogOpen" class="dialog-backdrop" @click.self="close">
    <div class="dialog" role="dialog" aria-labelledby="new-person-title">
      <header class="dialog-header">
        <h2 id="new-person-title">{{ isEdit ? 'Edit person' : 'New person' }}</h2>
        <button class="icon-btn" @click="close" aria-label="Close">✕</button>
      </header>

      <div class="dialog-body">
        <div class="field-row">
          <label class="field">
            <span class="field-label">First name *</span>
            <input v-model="firstName" type="text" maxlength="100" required />
          </label>
          <label class="field">
            <span class="field-label">Last name *</span>
            <input v-model="lastName" type="text" maxlength="100" required />
          </label>
        </div>

        <div class="field">
          <span class="field-label">Citizenships</span>
          <div class="chip-input" @click="() => (($refs.citInput as HTMLInputElement).focus())">
            <span v-for="(c, i) in citizenships" :key="`${c}-${i}`" class="chip">
              {{ c }}
              <button type="button" class="chip-x" @click.stop="removeCitizenship(i)">×</button>
            </span>
            <input
              ref="citInput"
              v-model="citizenshipDraft"
              type="text"
              placeholder="Type and press Enter or comma"
              class="chip-input-field"
              maxlength="60"
              @keydown="handleCitizenshipKeydown"
              @paste="handleChipPaste($event, citizenships)"
            />
          </div>
        </div>

        <div class="field">
          <span class="field-label">Passport numbers ({{ passportNumbers.length }}/{{ MAX_ENTRIES }})</span>
          <div class="chip-input" @click="() => (($refs.paspInput as HTMLInputElement).focus())">
            <span v-for="(p, i) in passportNumbers" :key="`${p}-${i}`" class="chip">
              {{ p }}
              <button type="button" class="chip-x" @click.stop="removePassport(i)">×</button>
            </span>
            <input
              ref="paspInput"
              v-model="passportDraft"
              type="text"
              placeholder="Type and press Enter or comma"
              class="chip-input-field"
              maxlength="40"
              @keydown="handlePassportKeydown"
              @paste="handleChipPaste($event, passportNumbers, MAX_ENTRIES)"
            />
          </div>
        </div>

        <div class="field">
          <span class="field-label">Phone numbers ({{ phones.length }}/{{ MAX_ENTRIES }})</span>
          <div class="chip-input" @click="() => (($refs.phoneInput as HTMLInputElement).focus())">
            <span v-for="(n, i) in phones" :key="`${n}-${i}`" class="chip">
              {{ n }}
              <button type="button" class="chip-x" @click.stop="removePhone(i)">×</button>
            </span>
            <input
              ref="phoneInput"
              v-model="phoneDraft"
              type="tel"
              placeholder="Type and press Enter or comma"
              class="chip-input-field"
              maxlength="40"
              @keydown="handlePhoneKeydown"
              @paste="handleChipPaste($event, phones, MAX_ENTRIES)"
            />
          </div>
        </div>

        <label class="field">
          <span class="field-label">Physical description</span>
          <textarea
            v-model="physicalDescription"
            rows="3"
            maxlength="2000"
            placeholder="Height, build, distinctive features…"
          />
        </label>

        <div v-if="conflict" class="form-conflict">
          <span>Someone changed this person in the meantime. Your changes were not saved.</span>
          <button class="btn ghost small" @click="loadLatest">Load latest version</button>
        </div>
        <div v-if="error" class="form-error">{{ error }}</div>
      </div>

      <footer class="dialog-footer">
        <button class="btn ghost" @click="close" :disabled="submitting">Cancel</button>
        <button class="btn primary" @click="submit" :disabled="submitting || conflict">
          {{ submitting ? 'Saving…' : isEdit ? 'Save' : 'Create person' }}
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
  width: min(560px, 92vw);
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

.field {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.field-label {
  font-size: 0.8rem;
  color: #94a3b8;
  letter-spacing: 0.03em;
}

.field input,
.field textarea {
  background: #0f1117;
  border: 1px solid #2d3148;
  color: #e2e8f0;
  padding: 8px 10px;
  border-radius: 6px;
  font: inherit;
  font-size: 0.9rem;
}

.field input:focus,
.field textarea:focus {
  outline: none;
  border-color: #6366f1;
}

.field textarea { resize: vertical; }

.field-row {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 12px;
}

.chip-input {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  background: #0f1117;
  border: 1px solid #2d3148;
  border-radius: 6px;
  padding: 6px 8px;
  min-height: 38px;
  cursor: text;
}

.chip-input:focus-within {
  border-color: #6366f1;
}

.chip {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  background: #312e81;
  color: #c7d2fe;
  padding: 2px 6px 2px 8px;
  border-radius: 12px;
  font-size: 0.8rem;
}

.chip-x {
  background: transparent;
  border: none;
  color: #c7d2fe;
  cursor: pointer;
  font-size: 0.9rem;
  line-height: 1;
  padding: 0 2px;
}

.chip-x:hover { color: white; }

.chip-input-field {
  flex: 1;
  min-width: 120px;
  background: transparent !important;
  border: none !important;
  padding: 2px 0 !important;
  color: #e2e8f0;
  font: inherit;
  font-size: 0.85rem;
}

.chip-input-field:focus { outline: none; }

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

.btn.primary { background: #6366f1; color: white; }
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
