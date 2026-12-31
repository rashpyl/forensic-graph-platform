<script setup lang="ts">
import { ref, watch } from 'vue'

import { formatIsoDay, parseDayEU } from '@/composables/useDateTime'

/**
 * Date field in the European day-first format (dd.mm.yyyy) for every user. The native
 * date input cannot do this: it follows the language of the browser. Here the text is typed
 * into a plain field, and the button opens the browser's own calendar.
 *
 * The model is an ISO day (`yyyy-MM-dd`) or '' when the field is empty or not a date, so a
 * half-typed date never leaves the previous one in force. With `lazy` the model changes
 * only when the field is left, not on every key.
 */
const props = defineProps<{ lazy?: boolean; required?: boolean; ariaLabel?: string }>()
const model = defineModel<string>({ required: true })

const text = ref(formatIsoDay(model.value))
const isInvalid = ref(false)
const field = ref<HTMLInputElement | null>(null)
const native = ref<HTMLInputElement | null>(null)
const canPick = 'showPicker' in HTMLInputElement.prototype

/** The value this field set itself; the watcher must not rewrite the text being typed. */
let own: string | null = null

function commit(): void {
  const day = parseDayEU(text.value) ?? ''
  if (day !== model.value) {
    own = day
    model.value = day
  }
}

function markValidity(): void {
  isInvalid.value = text.value.trim() !== '' && parseDayEU(text.value) === null
  field.value?.setCustomValidity(isInvalid.value ? 'Enter the date as dd.mm.yyyy, for example 05.03.2026.' : '')
}

function onInput(): void {
  // Complaining about a date that is still being typed would only distract.
  isInvalid.value = false
  field.value?.setCustomValidity('')
  if (!props.lazy) commit()
}

function onChange(): void {
  const day = parseDayEU(text.value)
  if (day) text.value = formatIsoDay(day)
  markValidity()
  commit()
}

function openCalendar(): void {
  native.value?.showPicker()
}

function onPicked(event: Event): void {
  text.value = formatIsoDay((event.target as HTMLInputElement).value)
  onChange()
}

watch(model, (value) => {
  const isOwn = value === own
  own = null
  if (isOwn) return
  text.value = formatIsoDay(value)
  markValidity()
})
</script>

<template>
  <span class="date-input" :class="{ invalid: isInvalid }">
    <input
      ref="field"
      v-model="text"
      type="text"
      inputmode="numeric"
      autocomplete="off"
      placeholder="dd.mm.yyyy"
      maxlength="14"
      :required="required"
      :aria-label="ariaLabel"
      :aria-invalid="isInvalid"
      :title="isInvalid ? 'Enter the date as dd.mm.yyyy' : undefined"
      @input="onInput"
      @change="onChange"
    />
    <template v-if="canPick">
      <button type="button" class="calendar" aria-label="Open the calendar" title="Open the calendar" @click.prevent="openCalendar">
        <svg viewBox="0 0 16 16" width="14" height="14" aria-hidden="true">
          <path d="M2 3.5h12v10H2zM2 6.5h12M5 2v3M11 2v3" fill="none" stroke="currentColor" stroke-width="1.3" />
        </svg>
      </button>
      <input
        ref="native"
        class="native"
        type="date"
        tabindex="-1"
        aria-hidden="true"
        :value="model"
        @change="onPicked"
      />
    </template>
  </span>
</template>

<style scoped>
.date-input {
  position: relative;
  display: inline-flex;
  align-items: center;
  width: 9.2em;
  border: 1px solid #2d3148;
  border-radius: 6px;
  background: #0f1117;
  color: #e2e8f0;
}
.date-input:focus-within { border-color: #6366f1; }
.date-input.invalid { border-color: #ef4444; }

.date-input input[type='text'] {
  flex: 1;
  min-width: 0;
  width: 100%;
  padding: 5px 0 5px 8px;
  border: none;
  outline: none;
  background: transparent;
  color: inherit;
  font: inherit;
}

.calendar {
  display: flex;
  padding: 4px 7px;
  border: none;
  background: transparent;
  color: #94a3b8;
  cursor: pointer;
}
.calendar:hover,
.calendar:focus-visible { color: #e2e8f0; }

/* Only the anchor of the browser's calendar, never seen or reached itself. */
.native {
  position: absolute;
  left: 0;
  bottom: 0;
  width: 100%;
  height: 100%;
  opacity: 0;
  pointer-events: none;
  color-scheme: dark;
}
</style>
