<script setup lang="ts">
// M02-A · PO waiting to be received at my branch (US-001, Slice 3).
interface ReceivablePo {
  id: string
  number: string
  status: 'Sent' | 'PartiallyReceived'
  supplier: string
  supplierCategory: string
  sentAt: string | null
  autoCancelAt: string | null
  lineCount: number
  qtyOrdered: number
  qtyOutstanding: number
  unitSummary: string
  hasReceived: boolean
}

useHead({ title: 'รับของ · StockScribe' })

const auth = useAuthStore()
const me = computed(() => auth.me!)
const canReceive = computed(() => (me.value.role === 'Staff' || me.value.role === 'BranchManager') && me.value.branch)

const { data: pos, status, refresh } = useFetch<ReceivablePo[]>(() => `/api/v1/branches/${me.value.branch?.id}/receivable-pos`, {
  server: false,
  immediate: !!canReceive.value,
  default: () => [],
})

const search = ref('')
const filtered = computed(() => {
  const q = search.value.trim().toLowerCase()
  return q ? pos.value.filter((p) => p.number.toLowerCase().includes(q) || p.supplier.toLowerCase().includes(q)) : pos.value
})
const totalOutstanding = computed(() => pos.value.reduce((sum, p) => sum + p.qtyOutstanding, 0))

// Re-render countdowns every minute.
const now = ref(new Date())
let timer: ReturnType<typeof setInterval> | undefined
onMounted(() => (timer = setInterval(() => (now.value = new Date()), 60_000)))
onBeforeUnmount(() => clearInterval(timer))
</script>

<template>
  <MobileShell active="receiving">
    <div v-if="!canReceive" class="rounded-lg bg-surface p-6 text-center" role="alert">
      <p class="text-title-md text-ink">หน้านี้สำหรับพนักงานและผู้จัดการสาขา</p>
      <NuxtLink to="/" class="mt-3 inline-block text-primary hover:underline">กลับหน้าแรก</NuxtLink>
    </div>

    <template v-else>
      <div class="flex items-start justify-between gap-3">
        <div>
          <p class="flex items-center gap-1.5 text-label-md text-primary"><span class="size-2 rounded-full bg-primary" /> จุดรับสินค้า {{ me.branch!.name }}</p>
          <p class="mt-0.5 text-body-md text-ink">วันนี้ {{ todayInBangkok() }} · {{ me.name }}</p>
        </div>
        <button type="button" class="flex min-h-11 items-center gap-1 rounded-lg border border-hairline bg-surface px-3 text-title-md text-primary shadow-sm" title="สแกนบาร์โค้ด · เร็วๆ นี้" disabled>
          <AppIcon name="qr_code_scanner" /> สแกน
        </button>
      </div>

      <div class="mt-4 flex items-center gap-3 rounded-lg bg-surface p-3 shadow-sm">
        <span class="flex size-11 items-center justify-center rounded-lg bg-lilac-tint text-primary"><AppIcon name="local_shipping" /></span>
        <div class="flex-1">
          <p class="text-title-md text-ink">รอตรวจรับ {{ pos.length }} ใบ</p>
          <p class="text-body-sm text-muted">ส่งของเข้า {{ me.branch!.name }}</p>
        </div>
        <div class="text-right">
          <span class="rounded-full bg-sky/60 px-2.5 py-1 text-title-md text-ink tabular">{{ totalOutstanding }}</span>
          <p class="mt-1 text-label-sm text-muted">หน่วยซื้อค้างรับ</p>
        </div>
      </div>

      <label class="relative mt-4 flex items-center">
        <span class="sr-only">ค้นหา</span>
        <AppIcon name="search" class="absolute left-3 text-muted" />
        <input v-model="search" type="search" placeholder="ค้นหาเลข PO หรือผู้ขาย…" class="min-h-12 w-full rounded-lg border border-hairline bg-surface pl-10 pr-3 text-body-md" />
      </label>

      <div class="mt-5 flex items-center justify-between">
        <h1 class="flex items-center gap-2 font-display text-headline-sm text-ink">
          รอรับของ <span class="rounded-full bg-lilac-tint px-2 text-label-md text-primary">{{ filtered.length }}</span>
        </h1>
        <button type="button" class="text-body-sm text-muted hover:text-primary" @click="() => refresh()">
          <AppIcon name="refresh" :size="16" class="align-[-3px]" /> โหลดใหม่
        </button>
      </div>

      <p v-if="status === 'pending' && pos.length === 0" class="mt-4 text-body-md text-muted" role="status">กำลังโหลด…</p>
      <p v-else-if="status === 'error'" class="mt-4 rounded-lg bg-danger-bg p-4 text-body-md text-danger" role="alert">โหลดรายการไม่ได้ ลองใหม่อีกครั้ง</p>
      <div v-else-if="filtered.length === 0" class="mt-4 rounded-lg bg-surface p-6 text-center">
        <AppIcon name="task_alt" :size="32" class="text-success" />
        <p class="mt-2 text-title-md text-ink">ไม่มี PO รอรับของ</p>
        <p class="text-body-sm text-muted">ผู้จัดการ/เจ้าของ กด "รีเซ็ตข้อมูลเดโม" ที่หน้าอนุมัติเพื่อเริ่มใหม่ได้</p>
      </div>

      <ul class="mt-3 flex flex-col gap-3">
        <li v-for="po in filtered" :key="po.id">
          <NuxtLink :to="`/receiving/${po.id}`" class="block rounded-lg bg-surface p-4 shadow-sm transition-colors hover:bg-row-hover">
            <div class="flex items-center justify-between gap-2">
              <span class="font-mono text-title-md text-ink">{{ po.number }}</span>
              <span
                class="rounded-full px-2.5 py-0.5 text-label-sm"
                :class="po.status === 'PartiallyReceived' ? 'bg-warning-bg text-warning' : 'bg-neutral-bg text-neutral'"
              >● {{ po.status === 'PartiallyReceived' ? 'รับบางส่วน' : 'ส่งแล้ว' }}</span>
            </div>
            <div class="mt-3 flex items-center gap-3">
              <span class="flex size-12 shrink-0 items-center justify-center rounded-lg bg-lilac-tint text-primary"><AppIcon :name="po.hasReceived ? 'inventory' : 'package_2'" :size="24" /></span>
              <div class="min-w-0 flex-1">
                <p class="truncate text-title-md text-ink">{{ po.supplier }}</p>
                <p class="truncate text-body-sm text-muted">{{ po.supplierCategory || 'สินค้าทั่วไป' }}</p>
              </div>
              <AppIcon name="chevron_right" class="text-muted" />
            </div>
            <div class="mt-3 flex flex-wrap gap-2">
              <span class="inline-flex items-center gap-1 rounded-full bg-lilac-tint/70 px-2.5 py-1 text-label-sm text-primary">
                <AppIcon name="inventory_2" :size="14" /> {{ po.lineCount }} รายการ · {{ po.qtyOrdered }} {{ po.unitSummary }}
              </span>
              <span v-if="po.hasReceived" class="inline-flex items-center gap-1 rounded-full bg-danger-bg px-2.5 py-1 text-label-sm text-danger">
                <AppIcon name="warning" :size="14" /> ค้างส่ง {{ po.qtyOutstanding }}
              </span>
              <span v-if="po.sentAt" class="inline-flex items-center gap-1 rounded-full bg-lilac-tint/70 px-2.5 py-1 text-label-sm text-primary">
                <AppIcon name="schedule" :size="14" /> ส่ง PO {{ formatDateTime(po.sentAt) }}
              </span>
            </div>
            <div v-if="po.hasReceived" class="mt-3 flex items-center justify-between gap-2 rounded bg-canvas px-3 py-2 text-body-sm">
              <span class="flex items-center gap-1 text-muted"><AppIcon name="timer" :size="16" /> สถานะรอบค้างส่ง</span>
              <strong class="text-ink tabular">
                {{ timeLeft(po.autoCancelAt, now) ? `ยกเลิกอัตโนมัติใน ${timeLeft(po.autoCancelAt, now)}` : 'เกินกำหนด 7 วัน' }}
              </strong>
            </div>
          </NuxtLink>
        </li>
      </ul>

      <div class="mt-4 flex gap-3 rounded-lg border border-hairline bg-surface p-4">
        <AppIcon name="info" class="text-primary" />
        <div>
          <p class="text-title-md text-ink">ข้อปฏิบัติการรับของแช่เย็น</p>
          <p class="text-body-sm text-muted">ตรวจอุณหภูมิหลังกระบะต่ำกว่า 4°C ก่อนกดรับ และกรอกเลขล็อตกับวันหมดอายุทุกครั้ง</p>
        </div>
      </div>
    </template>
  </MobileShell>
</template>
