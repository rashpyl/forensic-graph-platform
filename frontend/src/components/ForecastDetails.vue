<script setup lang="ts">
import { computed } from 'vue'

import { formatDateTimeEU } from '@/composables/useDateTime'
import { labelForEventType } from '@/composables/useEventType'
import { likelyHours, likelyWeekdays, percent, radiusText } from '@/composables/useForecast'
import type { CaseForecastDto, ForecastRunDto } from '@/types/api'

/**
 * What the forecast says about the possible next event of a case: how likely, what, when,
 * where and why, and what really followed if that is recorded. Used in the event panel and in
 * the graph (`compact`: without the reasons).
 */
const props = defineProps<{ forecast: CaseForecastDto; run: ForecastRunDto; compact?: boolean }>()

const hours = computed(() => likelyHours(props.forecast))
const weekdays = computed(() => likelyWeekdays(props.forecast))
const places = computed(() => props.forecast.places.filter((p) => p.address || p.latitude != null))
</script>

<template>
  <div class="forecast">
    <div v-if="forecast.isStale" class="stale">
      The case has changed since this forecast; it holds for the case as it was then.
    </div>
    <div class="odds" title="The model's estimate, learned from all cases with linked events. On generated test data with only part of the links recorded, a next event came more often than estimated; with complete cases the estimate was close to the real share.">
      Another event: <strong>{{ percent(forecast.probability30) }}</strong> within 30 days,
      <strong>{{ percent(forecast.probability7) }}</strong> within 7 days
      <span class="muted">from {{ formatDateTimeEU(run.asOf) }}</span>
    </div>

    <template v-if="forecast.isLikely">
      <dl>
        <template v-if="forecast.types.length">
          <dt>What</dt>
          <dd>
            <span v-for="(t, i) in forecast.types" :key="t.type">{{ i ? ', ' : '' }}{{ labelForEventType(t.type) }} ({{ percent(t.probability) }})</span>
          </dd>
        </template>
        <dt>Hours</dt>
        <dd v-if="hours">{{ hours.text }} <span class="muted">({{ percent(hours.share) }}, {{ run.timeZone }})</span></dd>
        <dd v-else class="muted">no clear pattern</dd>
        <dt>Days</dt>
        <dd v-if="weekdays">{{ weekdays.text }} <span class="muted">({{ percent(weekdays.share) }})</span></dd>
        <dd v-else class="muted">no clear pattern</dd>
        <template v-if="places.length">
          <dt>Where</dt>
          <dd>
            <template v-if="forecast.radiusKm">within {{ radiusText(forecast.radiusKm) }} of</template>
            <ol>
              <li v-for="p in places" :key="p.eventId">
                {{ p.address ?? `${p.latitude!.toFixed(4)}, ${p.longitude!.toFixed(4)}` }}
                <span class="muted">({{ p.visits }}×)</span>
              </li>
            </ol>
          </dd>
        </template>
      </dl>
    </template>

    <ul v-if="!compact && forecast.factors.length" class="factors">
      <li v-for="f in forecast.factors" :key="f.factor">
        <span class="sign" :class="f.effect >= 0 ? 'plus' : 'minus'">{{ f.effect >= 0 ? '+' : '−' }}</span>
        {{ f.text }}
      </li>
    </ul>

    <div v-if="forecast.followedBy" class="followed">
      What followed: {{ labelForEventType(forecast.followedBy.eventType) }},
      {{ formatDateTimeEU(forecast.followedBy.occurredAt)
      }}<template v-if="forecast.followedBy.address">, {{ forecast.followedBy.address }}</template>
    </div>
  </div>
</template>

<style scoped>
.forecast { display: flex; flex-direction: column; gap: 6px; font-size: 0.8rem; color: #e2e8f0; }
.muted { color: #94a3b8; }
.stale { color: #fbbf24; }
.odds strong { color: #f9a8d4; }
dl { display: grid; grid-template-columns: auto 1fr; gap: 3px 10px; margin: 0; }
dt { color: #94a3b8; }
dd { margin: 0; }
ol { margin: 0; padding-left: 18px; }
.factors { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 2px; }
.sign { display: inline-block; width: 12px; font-weight: 700; }
.plus { color: #4ade80; }
.minus { color: #fca5a5; }
.followed { padding-top: 4px; border-top: 1px solid #2d3148; color: #a5b4fc; }
</style>
