<script setup lang="ts">
import { computed } from 'vue'
import { formatDateEU } from '@/composables/useDateTime'
import type { PersonListItemDto } from '@/types/api'

/**
 * One person in an autocomplete list: the name, and below it what tells
 * namesakes apart — citizenship, number of events and the latest one, e.g.
 * "CZ · 4 events · last: Apartment burglary, Brno, 12.10.2026".
 */
const props = defineProps<{
  person: PersonListItemDto
}>()

/** Addresses read "street, city[, country]"; the city is the second part. */
function cityOf(address: string | null | undefined): string | null {
  const parts = (address ?? '').split(',').map((p) => p.trim()).filter(Boolean)
  return parts[1] ?? null
}

const details = computed(() => {
  const p = props.person
  const parts: string[] = []
  if (p.citizenships.length) parts.push(p.citizenships.join(', '))
  parts.push(p.eventCount === 1 ? '1 event' : `${p.eventCount} events`)
  const last = p.lastEvent
  if (last) {
    const where = [last.title, cityOf(last.address), formatDateEU(last.occurredAt)].filter(Boolean)
    parts.push(`last: ${where.join(', ')}`)
  }
  return parts.join(' · ')
})
</script>

<template>
  <span class="person-suggestion">
    <span class="ps-name">{{ person.firstName }} {{ person.lastName }}</span>
    <span class="ps-details" :title="person.lastEvent?.address ?? undefined">{{ details }}</span>
  </span>
</template>

<style scoped>
.person-suggestion {
  display: flex;
  flex-direction: column;
  min-width: 0;
}

.ps-details {
  color: #94a3b8;
  font-size: 0.75rem;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
</style>
