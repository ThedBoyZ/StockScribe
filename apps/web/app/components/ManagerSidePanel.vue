<script setup lang="ts">
// W02-A right column. Outstanding deliveries are real (US-001, Slice 3) for branch managers;
// the waste index is design sample data until Slice 6.
interface ReceivablePo { id: string; number: string; status: string; supplier: string; autoCancelAt: string | null; qtyOutstanding: number; unitSummary: string; hasReceived: boolean }

const auth = useAuthStore()
const branch = computed(() => auth.me?.branch ?? null)
const { data: pos } = useFetch<ReceivablePo[]>(() => `/api/v1/branches/${branch.value?.id}/receivable-pos`, {
  server: false,
  immediate: auth.me?.role === 'BranchManager' && !!branch.value,
  default: () => [],
})
// Most urgent first: closest to the 7-day auto-cancel.
const urgent = computed(() => [...pos.value].sort((a, b) => (a.autoCancelAt ?? '').localeCompare(b.autoCancelAt ?? '')).slice(0, 3))
const now = new Date()
</script>

<template>
  <div class="flex flex-col gap-6">
    <!-- Outstanding deliveries -->
    <section class="rounded-lg bg-surface p-5 shadow-sm" aria-labelledby="outstanding-heading">
      <div class="flex items-center justify-between gap-2">
        <h2 id="outstanding-heading" class="flex items-center gap-2 text-title-md text-ink"><AppIcon name="local_shipping" class="text-primary" /> ติดตามของค้างส่ง</h2>
        <NuxtLink v-if="branch && auth.me?.role === 'BranchManager'" to="/receiving" class="text-label-md text-primary hover:underline">ทั้งหมด {{ pos.length }}</NuxtLink>
        <span v-else class="text-label-sm text-muted">ดูได้ในโหมดสาขา</span>
      </div>

      <p class="mt-4 flex gap-2 rounded bg-canvas p-3 text-body-sm text-muted">
        <AppIcon name="info" :size="18" class="text-primary" />
        <span>ยอดค้างส่งจะถูกระบบ <strong class="text-ink">ยกเลิกอัตโนมัติเมื่อครบ 7 วัน</strong> นับจากวันที่ส่ง PO</span>
      </p>

      <p v-if="urgent.length === 0" class="mt-4 text-body-sm text-muted">ไม่มี PO ค้างรับของ</p>

      <NuxtLink
        v-for="(po, i) in urgent"
        :key="po.id"
        :to="`/receiving/${po.id}`"
        class="mt-4 block p-4 transition-colors hover:bg-row-hover"
        :class="i === 0 ? 'border-l-4 border-warning bg-warning-bg/40' : 'rounded bg-canvas/70'"
      >
        <div class="flex items-start justify-between gap-2">
          <p class="font-mono text-label-md text-ink">{{ po.number }}</p>
          <span class="rounded-full px-2 py-0.5 text-label-sm" :class="po.hasReceived ? 'bg-warning-bg text-warning' : 'bg-neutral-bg text-neutral'">
            {{ po.hasReceived ? 'รับบางส่วน' : 'ส่งแล้ว' }}
          </span>
        </div>
        <p class="text-title-md text-ink">{{ po.supplier }}</p>
        <p class="text-body-sm text-muted">ค้าง {{ po.qtyOutstanding }} {{ po.unitSummary }}</p>
        <div class="mt-3 flex items-center justify-between gap-2 rounded bg-surface p-3">
          <span class="flex items-center gap-1.5 text-body-sm text-muted"><span class="size-2 rounded-full bg-warning" /> เหลือเวลาก่อนตัดสิทธิ์</span>
          <span class="font-display text-title-md text-warning tabular">{{ timeLeft(po.autoCancelAt, now) ?? 'เกินกำหนด' }}</span>
        </div>
      </NuxtLink>
    </section>

    <!-- Waste index -->
    <section class="rounded-lg bg-surface p-5 shadow-sm" aria-labelledby="waste-heading">
      <div class="flex items-center justify-between gap-2">
        <h2 id="waste-heading" class="text-label-md uppercase tracking-wider text-muted">ดัชนีของเสียสาขาเดือนนี้</h2>
        <PreviewBadge :slice="6" />
      </div>
      <div class="mt-4 flex items-center gap-4">
        <div class="relative size-24 shrink-0">
          <svg viewBox="0 0 36 36" class="size-24 -rotate-90" aria-hidden="true">
            <circle cx="18" cy="18" r="15.9" fill="none" class="stroke-hairline" stroke-width="3.2" />
            <circle cx="18" cy="18" r="15.9" fill="none" class="stroke-primary" stroke-width="3.2" stroke-linecap="round" stroke-dasharray="58 100" />
          </svg>
          <span class="absolute inset-0 flex items-center justify-center font-display text-headline-sm text-ink">-58%</span>
        </div>
        <div>
          <p class="font-display text-headline-sm text-ink">ของเสียลดลง 58%</p>
          <p class="text-body-sm text-muted">มูลค่าเสียทิ้งลดจาก <s>฿9,600</s> สู่ ฿4,030</p>
        </div>
      </div>
      <p class="mt-4 flex items-center gap-2 rounded bg-success-bg p-3 text-label-md text-success">
        <AppIcon name="verified" :size="18" /> เป้าหมายสาขา: ของเสียต่ำกว่า ฿5,000 / เดือน (ผ่านเกณฑ์)
      </p>
    </section>

    <!-- Receiving shortcut -->
    <NuxtLink v-if="branch && auth.me?.role === 'BranchManager'" to="/receiving" class="flex items-center gap-3 rounded-lg bg-surface p-4 shadow-sm hover:bg-row-hover">
      <span class="flex size-10 items-center justify-center rounded-full bg-lilac-tint text-primary"><AppIcon name="inventory" /></span>
      <div class="flex-1">
        <p class="text-title-md text-ink">ตรวจรับสินค้าเข้า{{ branch.name }}</p>
        <p class="text-body-sm text-muted">รอตรวจรับ {{ pos.length }} PO</p>
      </div>
      <AppIcon name="chevron_right" class="text-muted" />
    </NuxtLink>
  </div>
</template>
