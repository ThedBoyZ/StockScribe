<script setup lang="ts">
// M02-B receive against a PO · M02-C validation · M02-D receipt sheet (US-001 AC 1–7, 9).
interface ReceivingLine {
  allocationId: string
  productName: string
  category: string
  hasExpiry: boolean
  unit: string
  unitFactor: number
  baseUnit: string
  qtyOrdered: number
  qtyReceived: number
  outstanding: number
}
interface Receiving {
  id: string
  number: string
  status: string
  supplier: string
  branch: string
  sentAt: string | null
  autoCancelAt: string | null
  lines: ReceivingLine[]
}
interface Receipt {
  id: string
  number: string
  receivedAt: string
  receivedBy: string
  branch: string
  po: { id: string; number: string; status: string }
  totalQty: number
  lotCount: number
  lines: { product: string; unit: string; qty: number; qtyOrdered: number; qtyReceivedTotal: number; outstandingAfter: number; lotNo: string; expiryDate: string | null }[]
}
interface FormLine { qty: number; lotNo: string; expiryDate: string }

useHead({ title: 'ตรวจรับสินค้า · StockScribe' })

const route = useRoute()
const auth = useAuthStore()
const branchId = computed(() => auth.me?.branch?.id)

const { data: po, status, error, refresh } = useFetch<Receiving>(() => `/api/v1/purchase-orders/${route.params.id}/receiving`, {
  query: { branchId },
  server: false,
})

const form = ref<FormLine[]>([])
const lotSuffix = String.fromCharCode(65 + Math.floor(Math.random() * 6)) // A–F
watch(po, (value) => {
  if (!value) return
  const yymm = bangkokDate().slice(2, 7).replace('-', '')
  // Default: everything outstanding arrived (the common case); staff lower it when short.
  form.value = value.lines.map((l, i) => ({
    qty: l.outstanding,
    lotNo: l.hasExpiry ? `L${yymm}-${lotSuffix}${i + 1}` : '',
    expiryDate: '',
  }))
}, { immediate: true })

// One key per form; kept across retries so a double tap or timeout never creates two receipts (AC 9).
const idempotencyKey = ref(crypto.randomUUID())
const errors = ref<Record<string, string>>({})
const serverMessage = ref<string | null>(null)
const saving = ref(false)
const receipt = ref<Receipt | null>(null)

const expiryChoices = [bangkokDate(7), bangkokDate(14), bangkokDate(30)]

const totals = computed(() => {
  const lines = po.value?.lines ?? []
  const receiving = form.value.reduce((s, f) => s + (Number(f.qty) || 0), 0)
  const outstanding = lines.reduce((s, l) => s + l.outstanding, 0)
  const units = [...new Set(lines.map((l) => l.unit))]
  return { receiving, outstanding, shortAfter: outstanding - receiving, unit: units.length === 1 ? units[0] : 'หน่วยซื้อ' }
})
const completeLines = computed(() => (po.value?.lines ?? []).filter((l, i) => l.outstanding === 0 || form.value[i]?.qty === l.outstanding).length)

function step(i: number, delta: number) {
  const line = po.value!.lines[i]!
  const f = form.value[i]!
  f.qty = Math.min(line.outstanding, Math.max(0, (Number(f.qty) || 0) + delta))
  delete errors.value[`${i}.qty`]
}

/** Client-side check mirrors the API rules, so most mistakes never leave the phone (AC 4, 5). */
function validate(): boolean {
  const next: Record<string, string> = {}
  po.value!.lines.forEach((line, i) => {
    const f = form.value[i]!
    if (f.qty > line.outstanding) next[`${i}.qty`] = `รับได้ไม่เกิน ${line.outstanding}`
    if (f.qty < 0) next[`${i}.qty`] = 'จำนวนต้องไม่ติดลบ'
    if (f.qty > 0 && line.hasExpiry) {
      if (!f.expiryDate) next[`${i}.expiryDate`] = 'กรุณาระบุวันหมดอายุ'
      else if (f.expiryDate < bangkokDate()) next[`${i}.expiryDate`] = 'วันหมดอายุต้องไม่ก่อนวันนี้'
      if (!f.lotNo.trim()) next[`${i}.lotNo`] = 'กรุณาระบุเลขล็อต'
    }
  })
  if (totals.value.receiving === 0) next.form = 'กรอกจำนวนที่รับอย่างน้อย 1 รายการ'
  errors.value = next
  return Object.keys(next).length === 0
}

async function submit() {
  serverMessage.value = null
  if (!po.value || saving.value || !validate()) return
  const sent = po.value.lines.map((l, i) => ({ line: l, index: i, f: form.value[i]! })).filter((x) => x.f.qty > 0)
  saving.value = true
  try {
    receipt.value = await $fetch<Receipt>('/api/v1/goods-receipts', {
      method: 'POST',
      headers: { 'Idempotency-Key': idempotencyKey.value },
      body: {
        poId: po.value.id,
        branchId: branchId.value,
        lines: sent.map((x) => ({
          allocationId: x.line.allocationId,
          qty: x.f.qty,
          lotNo: x.f.lotNo.trim() || null,
          expiryDate: x.line.hasExpiry ? x.f.expiryDate : null,
        })),
      },
    })
  } catch (e) {
    // AC 9: stay here, keep what was typed, show why. Map "lines[k].field" back to the form row.
    const data = (e as { data?: { title?: string; errors?: Record<string, string[]> } }).data
    const mapped: Record<string, string> = {}
    for (const [key, messages] of Object.entries(data?.errors ?? {})) {
      const m = /^lines\[(\d+)\]\.(\w+)$/.exec(key)
      const row = m ? sent[Number(m[1])] : undefined
      if (row && m) mapped[`${row.index}.${m[2]}`] = messages[0] ?? ''
    }
    errors.value = mapped
    serverMessage.value = data?.title ?? 'บันทึกไม่สำเร็จ ตรวจสอบสัญญาณแล้วกดบันทึกอีกครั้ง · ข้อมูลที่กรอกยังอยู่ครบ'
  } finally {
    saving.value = false
  }
}

function lineBadge(i: number) {
  const line = po.value!.lines[i]!
  const qty = form.value[i]?.qty ?? 0
  if (line.outstanding === 0) return { text: 'รับครบแล้ว', cls: 'bg-success-bg text-success' }
  if (qty === line.outstanding) return { text: 'ครบ', cls: 'bg-success-bg text-success' }
  return { text: `ขาด ${line.outstanding - qty} ${line.unit}`, cls: 'bg-danger-bg text-danger' }
}

function copyNumber() {
  if (po.value) navigator.clipboard?.writeText(po.value.number).catch(() => {})
}
</script>

<template>
  <MobileShell title="ตรวจรับสินค้า" back="/receiving" active="receiving">
    <p v-if="status === 'pending' && !po" class="text-body-md text-muted" role="status">กำลังโหลด…</p>

    <div v-else-if="error" class="rounded-lg bg-surface p-6 text-center" role="alert">
      <AppIcon name="block" :size="32" class="text-danger" />
      <p class="mt-2 text-title-md text-ink">{{ error.statusCode === 403 ? 'ไม่มีสิทธิ์' : 'เปิด PO นี้ไม่ได้' }}</p>
      <p class="text-body-sm text-muted">{{ problemTitle(error, 'ลองโหลดใหม่อีกครั้ง') }}</p>
      <button type="button" class="mt-4 min-h-11 rounded-full bg-lilac-tint px-5 text-title-md text-primary" @click="() => refresh()">ลองใหม่</button>
    </div>

    <template v-else-if="po">
      <!-- PO summary -->
      <section class="rounded-lg bg-surface p-4 shadow-sm">
        <div class="flex items-center justify-between gap-2">
          <button type="button" class="flex items-center gap-1 font-mono text-title-md text-ink" title="คัดลอกเลข PO" @click="copyNumber">
            {{ po.number }} <AppIcon name="content_copy" :size="16" class="text-muted" />
          </button>
          <span class="rounded-full px-2.5 py-0.5 text-label-sm" :class="po.status === 'PartiallyReceived' ? 'bg-warning-bg text-warning' : 'bg-neutral-bg text-neutral'">
            ● {{ po.status === 'PartiallyReceived' ? 'รับไม่ครบ' : 'รอรับ' }}
          </span>
        </div>
        <div class="mt-2 flex items-baseline justify-between gap-2">
          <p class="text-body-md text-ink">{{ po.supplier }} · {{ po.branch }}</p>
          <p class="shrink-0 text-title-md text-ink">ครบแล้ว {{ completeLines }} / {{ po.lines.length }}</p>
        </div>
        <div class="flex items-center justify-between text-body-sm text-muted">
          <span v-if="po.sentAt"><AppIcon name="local_shipping" :size="16" class="align-[-3px]" /> ส่ง PO {{ formatDateTime(po.sentAt) }}</span>
          <span class="tabular">{{ Math.round((completeLines / po.lines.length) * 100) }}%</span>
        </div>
        <div class="mt-2 h-2 overflow-hidden rounded-full bg-hairline">
          <div class="h-full rounded-full bg-primary transition-all" :style="{ width: `${(completeLines / po.lines.length) * 100}%` }" />
        </div>
      </section>

      <div class="mt-5 flex items-center justify-between">
        <h1 class="flex items-center gap-2 text-title-md text-ink"><AppIcon name="checklist" class="text-primary" /> รายการตรวจสอบรับสินค้า</h1>
        <span class="text-body-sm text-muted">ผู้ตรวจ: {{ auth.me?.name }}</span>
      </div>

      <!-- Lines -->
      <article v-for="(line, i) in po.lines" :key="line.allocationId" class="mt-3 rounded-lg bg-surface p-4 shadow-sm" :class="{ 'ring-2 ring-danger/40': errors[`${i}.qty`] || errors[`${i}.expiryDate`] || errors[`${i}.lotNo`] }">
        <div class="flex items-start gap-3">
          <span class="flex size-11 shrink-0 items-center justify-center rounded-lg bg-lilac-tint text-primary"><AppIcon :name="line.hasExpiry ? 'nutrition' : 'water_bottle'" /></span>
          <div class="min-w-0 flex-1">
            <p class="text-title-md text-ink">{{ line.productName }}</p>
            <p class="text-body-sm text-muted">
              สั่ง {{ line.qtyOrdered }} {{ line.unit }}<template v-if="line.unitFactor > 1"> · {{ line.unit }}ละ {{ line.unitFactor }} {{ line.baseUnit }}</template>
              <template v-if="line.qtyReceived"> · รับแล้ว {{ line.qtyReceived }}</template>
            </p>
          </div>
          <span class="shrink-0 rounded-full px-2.5 py-0.5 text-label-sm" :class="lineBadge(i).cls">● {{ lineBadge(i).text }}</span>
        </div>

        <template v-if="line.outstanding > 0 && form[i]">
          <!-- Stepper -->
          <div class="mt-3 flex items-center justify-between gap-3 rounded-lg bg-canvas p-3">
            <div>
              <label :for="`qty-${i}`" class="text-title-md text-ink">รับจริง ({{ line.unit }})</label>
              <p class="text-body-sm text-muted">ค้างรับ {{ line.outstanding }} {{ line.unit }}</p>
            </div>
            <div class="flex items-center gap-2">
              <button type="button" class="flex size-12 items-center justify-center rounded-lg bg-lilac-tint text-primary disabled:opacity-40" :disabled="form[i].qty <= 0" aria-label="ลด" @click="step(i, -1)"><AppIcon name="remove" /></button>
              <input
                :id="`qty-${i}`"
                v-model.number="form[i].qty"
                type="number"
                inputmode="numeric"
                min="0"
                :max="line.outstanding"
                class="h-12 w-14 rounded-lg border bg-surface text-center text-headline-sm tabular"
                :class="errors[`${i}.qty`] ? 'border-danger' : 'border-hairline'"
                :aria-invalid="!!errors[`${i}.qty`]"
              />
              <button type="button" class="flex size-12 items-center justify-center rounded-lg bg-lilac-tint text-primary disabled:opacity-40" :disabled="form[i].qty >= line.outstanding" aria-label="เพิ่ม" @click="step(i, 1)"><AppIcon name="add" /></button>
            </div>
          </div>
          <p v-if="errors[`${i}.qty`]" class="mt-1 text-body-sm text-danger" role="alert">{{ errors[`${i}.qty`] }}</p>

          <!-- Lot + expiry -->
          <template v-if="line.hasExpiry && form[i].qty > 0">
            <div class="mt-3 flex items-center justify-between gap-2">
              <span class="text-body-md text-muted">วันหมดอายุหน้ากล่อง <span class="text-danger">*</span></span>
              <label class="flex items-center gap-1 rounded bg-canvas px-2 py-1 text-label-sm text-muted">
                ล็อต
                <input v-model="form[i].lotNo" maxlength="40" class="w-24 bg-transparent font-mono text-ink" :class="{ 'text-danger': errors[`${i}.lotNo`] }" :aria-invalid="!!errors[`${i}.lotNo`]" aria-label="เลขล็อต" />
              </label>
            </div>
            <div class="mt-2 grid grid-cols-3 gap-2">
              <button
                v-for="d in expiryChoices"
                :key="d"
                type="button"
                class="min-h-11 rounded-lg border text-body-md transition-colors"
                :class="form[i].expiryDate === d ? 'border-primary bg-lilac-tint text-primary' : 'border-hairline bg-surface text-ink'"
                @click="form[i].expiryDate = d; delete errors[`${i}.expiryDate`]"
              >
                <AppIcon v-if="form[i].expiryDate === d" name="check" :size="16" class="align-[-3px]" /> {{ formatShortDate(d) }}
              </button>
            </div>
            <input
              v-model="form[i].expiryDate"
              type="date"
              :min="bangkokDate()"
              class="mt-2 min-h-11 w-full rounded-lg border bg-surface px-3 text-body-md"
              :class="errors[`${i}.expiryDate`] ? 'border-danger bg-danger-bg/40' : 'border-hairline'"
              :aria-invalid="!!errors[`${i}.expiryDate`]"
              aria-label="วันหมดอายุ (เลือกวันอื่น)"
            />
            <p v-if="errors[`${i}.expiryDate`] || errors[`${i}.lotNo`]" class="mt-1 text-body-sm text-danger" role="alert">
              {{ errors[`${i}.expiryDate`] ?? errors[`${i}.lotNo`] }}
            </p>
          </template>

          <p v-if="form[i].qty < line.outstanding" class="mt-3 flex gap-2 rounded-lg border border-warning/40 bg-warning-bg p-3 text-body-sm text-warning">
            <AppIcon name="schedule" :size="18" />
            ยอดค้างส่ง {{ line.outstanding - form[i].qty }} {{ line.unit }} จะถูกยกเลิกอัตโนมัติเมื่อครบ 7 วันหลังส่ง PO หากไม่มีการส่งเพิ่ม
          </p>
        </template>
      </article>

      <div class="mt-3 flex items-center gap-3 rounded-lg border border-hairline bg-surface p-3">
        <AppIcon name="barcode_scanner" class="text-primary" />
        <div class="flex-1">
          <p class="text-title-md text-ink">มีลังที่บาร์โค้ดไม่ตรง?</p>
          <p class="text-body-sm text-muted">สแกนเพื่อค้นหาและเทียบสเปก</p>
        </div>
        <button type="button" disabled class="min-h-11 rounded-lg bg-canvas px-3 text-label-md text-muted" title="เร็วๆ นี้">เปิดกล้อง</button>
      </div>
    </template>

    <!-- Sticky confirm bar -->
    <template v-if="po && !error" #footer>
      <div class="fixed inset-x-0 bottom-[68px] z-20 mx-auto max-w-md border-t border-hairline bg-surface/95 px-4 py-3 backdrop-blur">
        <p v-if="serverMessage || errors.form" class="mb-2 rounded bg-danger-bg px-3 py-2 text-body-sm text-danger" role="alert">{{ serverMessage ?? errors.form }}</p>
        <div class="mb-2 flex items-center justify-between text-body-md">
          <span class="flex items-center gap-1.5 text-ink"><span class="size-2 rounded-full bg-primary" /> <strong>รับรวม {{ totals.receiving }} {{ totals.unit }}</strong> <span class="text-muted">(จาก {{ totals.outstanding }})</span></span>
          <span v-if="totals.shortAfter > 0" class="rounded-full border border-warning/40 bg-warning-bg px-2.5 py-0.5 text-label-sm text-warning">ค้างส่ง {{ totals.shortAfter }} {{ totals.unit }}</span>
        </div>
        <button
          type="button"
          class="flex min-h-12 w-full items-center justify-center gap-2 rounded-lg bg-primary text-title-md text-surface shadow-md hover:bg-primary-hover disabled:opacity-60"
          :disabled="saving"
          @click="submit"
        >
          <AppIcon name="verified" /> {{ saving ? 'กำลังบันทึก…' : 'ยืนยันการรับของเข้าสต็อก' }}
        </button>
      </div>
    </template>
  </MobileShell>

  <!-- M02-D receipt sheet -->
  <div v-if="receipt" class="fixed inset-0 z-50 flex items-end justify-center bg-ink/40">
    <section class="w-full max-w-md rounded-t-xl bg-surface p-5 pb-8 shadow-modal" role="dialog" aria-modal="true" aria-labelledby="receipt-title">
      <div class="mx-auto mb-4 h-1 w-10 rounded-full bg-hairline" />
      <div class="flex flex-col items-center text-center">
        <span class="flex size-14 items-center justify-center rounded-full bg-success-bg text-success"><AppIcon name="check" :size="32" /></span>
        <h2 id="receipt-title" class="mt-3 font-display text-headline-sm text-ink">บันทึกรับของแล้ว</h2>
        <p class="text-body-sm text-muted">{{ formatDateTime(receipt.receivedAt) }} · โดย {{ receipt.receivedBy }} ({{ receipt.branch }})</p>
      </div>

      <div class="mt-4 rounded-lg border border-hairline p-4">
        <div class="flex items-center justify-between text-body-md">
          <span class="text-muted">ใบรับของ</span>
          <span class="rounded bg-sky/50 px-2 py-0.5 font-mono text-label-md text-ink">{{ receipt.number }}</span>
        </div>
        <div class="mt-2 flex items-center justify-between text-body-md">
          <span class="text-muted">อ้างอิง PO</span>
          <span class="font-mono text-ink">{{ receipt.po.number }}</span>
        </div>
        <ul class="mt-3 divide-y divide-hairline border-t border-hairline">
          <li v-for="line in receipt.lines" :key="line.product + line.lotNo" class="flex items-center justify-between gap-2 py-2">
            <div class="min-w-0">
              <p class="truncate text-title-md text-ink">{{ line.product }}</p>
              <p class="text-label-sm text-muted">Lot: {{ line.lotNo }}<template v-if="line.expiryDate"> · EXP: {{ formatShortDate(line.expiryDate) }}</template></p>
            </div>
            <span class="shrink-0 rounded px-2 py-0.5 text-label-md tabular" :class="line.outstandingAfter === 0 ? 'bg-success-bg text-success' : 'bg-warning-bg text-warning'">
              {{ line.qtyReceivedTotal }} / {{ line.qtyOrdered }} {{ line.unit }}
            </span>
          </li>
        </ul>
        <div class="mt-2 flex items-center justify-between border-t border-hairline pt-3 text-body-md">
          <span class="text-muted">สถานะ PO หลังตรวจรับ</span>
          <span class="rounded-full px-2.5 py-0.5 text-label-sm" :class="receipt.po.status === 'Closed' ? 'bg-success-bg text-success' : 'bg-warning-bg text-warning'">
            ● {{ receipt.po.status === 'Closed' ? 'รับครบ · ปิด PO' : 'รับบางส่วน' }}
          </span>
        </div>
      </div>

      <p class="mt-4 flex gap-2 rounded-lg border border-success/30 bg-success-bg p-3 text-body-sm text-success">
        <AppIcon name="inventory_2" />
        <span>สต็อก{{ receipt.branch }}อัปเดตแล้ว +{{ receipt.totalQty }} หน่วยซื้อ · บันทึก {{ receipt.lotCount }} ล็อตพร้อมวันหมดอายุ</span>
      </p>

      <NuxtLink to="/receiving" class="mt-4 flex min-h-12 w-full items-center justify-center gap-2 rounded-lg bg-primary text-title-md text-surface shadow-md hover:bg-primary-hover">
        <AppIcon name="home" /> กลับหน้ารับของ
      </NuxtLink>
    </section>
  </div>
</template>
