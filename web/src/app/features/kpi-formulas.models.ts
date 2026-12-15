/** KPI Engine (KPIs, datasets, parameters): what the API sends and takes (KpiFormulaService). */

export interface FormulaEdit {
  mode: 'rows' | 'scalar' | 'not-measured' | string;
  datasetKey: string | null;
  filterExpr: string | null;
  numeratorExpr: string | null;
  denominatorExpr: string | null;
  valueExpr: string | null;
  minExpr: string | null;
  minInclusive: boolean;
  maxExpr: string | null;
  maxInclusive: boolean;
  detailTemplate: string | null;
  notes: string | null;
}

export interface DefinitionDto {
  code: string; group: string; name: string; unit: string; better: string; aggregation: string; method: string; sourceText: string;
  rolling: boolean; sortOrder: number; engine: string; edited: boolean; updatedBy: string; updatedAt: string;
  /** Created in the KPI Engine (not built in): calculated by its published formula, and can be deleted. */
  custom: boolean;
}
/** group moves a created KPI to another group (built-in KPIs stay in theirs). */
export type DefinitionEdit = Pick<DefinitionDto, 'name' | 'unit' | 'better' | 'method' | 'sourceText' | 'rolling'> & { group?: string };
/** A KPI to create; cloneFrom copies that KPI's formula into its draft (and, with copyTargets, its baselines and targets). */
export interface NewKpi { code: string; group: string; aggregation: string; definition: DefinitionEdit; cloneFrom: string | null; copyTargets: boolean; }
export const AGGREGATIONS: { value: string; label: string; help: string }[] = [
  { value: 'rate', label: 'Rate', help: 'A share: numerator ÷ denominator. Hospitals and weeks add up as Σ numerators ÷ Σ denominators.' },
  { value: 'mean', label: 'Mean', help: 'An average of values (e.g. days or minutes). Hospitals add up as Σ values ÷ Σ n.' },
  { value: 'median', label: 'Median', help: 'The middle of the values. Hospitals add up as the median of every value.' },
  { value: 'count', label: 'Count', help: 'A number of rows. Hospitals add up as a sum.' },
];
/** The next free code of a group: A10 after A9. */
export function suggestCode(group: string, codes: string[]): string {
  const re = new RegExp(`^${group}(\\d+)$`, 'i');
  const max = codes.reduce((m, c) => { const x = re.exec(c); return x ? Math.max(m, Number(x[1])) : m; }, 0);
  return `${group}${max + 1}`;
}

export interface ParityMismatch { hospital: string; week: string; weekId: string; formula: number | null; coded: number | null; formulaBasis: number | null; codedBasis: number | null; error: string | null; }
export interface ParityDto { checkedAt: string; weeks: number; matches: number; mismatches: ParityMismatch[]; }

export interface FormulaVersionDto { id: string; version: number; status: string; formula: FormulaEdit; createdBy: string; createdAt: string; publishedBy: string | null; publishedAt: string | null; seeded: boolean; }
export interface FormulaListItem { definition: DefinitionDto; publishedVersion: number | null; hasDraft: boolean; datasetKey: string | null; mode: string; parity: ParityDto | null; }
export interface FormulaProblem { where: string; message: string; position: number; }
export interface FormulaDetail {
  definition: DefinitionDto; published: FormulaVersionDto | null; draft: FormulaVersionDto | null; versions: FormulaVersionDto[];
  datasetChain: string[]; parameters: string[]; problems: FormulaProblem[]; parity: ParityDto | null;
  /** Each parameter → where it is used: 'formula' (this KPI's own expressions) and the datasets that use it. */
  parameterSources: Record<string, string[]>;
}

export interface StepEdit { op: string; expr: string | null; keyExpr: string | null; orderExpr: string | null; alias: string | null; refDataset: string | null; refKeyExpr: string | null; notes: string | null; }
export interface DatasetEdit { name: string; description: string | null; baseKey: string; steps: StepEdit[]; }
export interface DatasetVersionDto { id: string; version: number; status: string; dataset: DatasetEdit; createdBy: string; createdAt: string; publishedBy: string | null; publishedAt: string | null; seeded: boolean; }
export interface DatasetListItem { key: string; name: string; description: string | null; baseKey: string; steps: number; publishedVersion: number | null; hasDraft: boolean; usedBy: string[]; }
export interface DatasetDetail {
  key: string; published: DatasetVersionDto | null; draft: DatasetVersionDto | null; versions: DatasetVersionDto[];
  usedBy: string[]; usedByDatasets: string[]; fields: string[]; problems: FormulaProblem[];
}

export interface ParameterDto {
  key: string; label: string; type: 'number' | 'text' | 'list' | string; value: unknown; default: unknown; unit: string | null;
  min: number | null; max: number | null; description: string | null; usedBy: string[]; edited: boolean; updatedBy: string; updatedAt: string;
}

export interface CatalogField { name: string; type: string; origin: string; description: string | null; }
export interface CatalogSource { key: string; name: string; description: string; fields: CatalogField[]; }
export interface FunctionDef { name: string; signature: string; description: string; aggregate: boolean; }
export interface FormulaCatalog {
  sources: CatalogSource[]; context: CatalogField[]; functions: FunctionDef[]; ops: Record<string, string>;
  templateVariables: { name: string; description: string }[]; datasets: string[]; parameters: string[]; hospitals: string[];
}

export type ExprKind = 'row' | 'scalar' | 'order' | 'template';
export interface ValidateResult { ok: boolean; problems: FormulaProblem[]; fields: string[]; }

export interface PreviewStep { order: number; op: string; label: string; in: number; out: number; note: string | null; dropped: Record<string, unknown>[]; }
export interface PreviewDataset { key: string; name: string; baseKey: string; baseRows: number; steps: PreviewStep[]; rows: number; }
export interface PreviewCoded { value: number | null; numerator: number | null; denominator: number | null; basis: number | null; detail: string | null; }
export interface PreviewSeriesPoint { weekId: string; title: string; weekStart: string; value: number | null; coded: number | null; match: boolean; error: string | null; }
export interface PreviewRow { counted: boolean; value: number | null; fields: Record<string, unknown>; }
export interface PreviewWeek { id: string; title: string; weekStart: string; hospital: string; hospitalName: string; imported: boolean; }
export interface PreviewResult {
  week: PreviewWeek | null; weeks: PreviewWeek[]; value: number | null; numerator: number | null; denominator: number | null; basis: number | null;
  detail: string | null; unit: string; coded: PreviewCoded | null; match: boolean | null; funnel: PreviewDataset[]; rows: PreviewRow[]; rowCount: number;
  series: PreviewSeriesPoint[]; problems: FormulaProblem[]; error: string | null;
  /** What a row's tick means: 'numerator' (a rate), 'range' (a mean or median: its value counts), or null (every row listed counts). */
  rowFlag: 'numerator' | 'range' | null; rowFlagExpr: string | null; flaggedCount: number | null;
}
export interface PreviewRequest {
  code?: string | null; formula?: FormulaEdit | null; datasetKey?: string | null; datasets?: Record<string, DatasetEdit> | null;
  parameters?: Record<string, unknown> | null; hospital?: string | null; weekId?: string | null; weeks?: number | null;
}

export const SOURCES = ['admissions', 'admissions_pool', 'ssi_pool', 'approvals', 'cancellations'];
export const OPS = ['filter', 'order', 'dedupe', 'derive', 'lookup', 'sequence', 'fallback'];
export const OP_LABELS: Record<string, string> = {
  filter: 'Filter rows', order: 'Sort', dedupe: 'One row per key', derive: 'Add a field', lookup: 'Look up a row', sequence: 'Number within groups', fallback: 'Fall back to another dataset',
};
export const MODES: { value: string; label: string; help: string }[] = [
  { value: 'rows', label: 'Rows of one dataset', help: 'Count the rows of a dataset (a rate: numerator ÷ the rows counted), or take a value from each row (mean, median).' },
  { value: 'scalar', label: 'Expressions across datasets', help: 'Numerator and denominator (or sum and number of values) are expressions such as count(cancellations_week) / (… + …).' },
  { value: 'not-measured', label: 'Not measured', help: 'The KPI has no value: only the detail line shows.' },
];
export const UNITS = ['%', 'days', 'min', 'hours', 'count'];
export const BETTERS = ['higher', 'lower', 'none'];

/** A KPI value as the dashboards show it. */
export function fmtValue(v: number | null | undefined, unit: string): string {
  if (v === null || v === undefined || Number.isNaN(v)) return '—';
  switch (unit) {
    case '%': return (v * 100).toFixed(1) + '%';
    case 'days': return v.toFixed(2) + ' days';
    case 'hours': return v.toFixed(1) + ' h';
    case 'min': return v.toFixed(0) + ' min';
    default: return Number.isInteger(v) ? v.toLocaleString('en') : v.toFixed(2);
  }
}

export function emptyStep(op = 'filter'): StepEdit {
  return { op, expr: null, keyExpr: null, orderExpr: null, alias: null, refDataset: null, refKeyExpr: null, notes: null };
}

/** The fields of an edit that differ between two versions, for History → compare. */
export function diffFields<T extends object>(a: T, b: T, labels: Record<string, string>): { field: string; from: string; to: string }[] {
  const out: { field: string; from: string; to: string }[] = [];
  for (const k of Object.keys(labels)) {
    const x = (a as Record<string, unknown>)[k], y = (b as Record<string, unknown>)[k];
    const sx = typeof x === 'object' ? JSON.stringify(x) : String(x ?? ''), sy = typeof y === 'object' ? JSON.stringify(y) : String(y ?? '');
    if (sx !== sy) out.push({ field: labels[k], from: sx, to: sy });
  }
  return out;
}

export const FORMULA_LABELS: Record<string, string> = {
  mode: 'Mode', datasetKey: 'Dataset', filterExpr: 'Rows counted', numeratorExpr: 'Numerator / sum', denominatorExpr: 'Denominator / n', valueExpr: 'Value',
  minExpr: 'Lowest value', minInclusive: 'Lowest included', maxExpr: 'Highest value', maxInclusive: 'Highest included', detailTemplate: 'Detail', notes: 'Notes',
};

/** KPI codes in reading order: A2, A3 … A9, B8, C1, C2 … C10 (not C1, C10, C11, C2). */
export function byCode(a: string, b: string): number {
  const pa = /^([A-Z]+)(\d+)$/i.exec(a), pb = /^([A-Z]+)(\d+)$/i.exec(b);
  if (!pa || !pb) return a.localeCompare(b);
  return pa[1].localeCompare(pb[1]) || Number(pa[2]) - Number(pb[2]);
}

/** Which calculation the app is set to use for the KPIs. A stored choice only: nothing calculates from it yet. */
export type CalculationSource = 'code' | 'engine';
/** One line of the Engine settings change log. */
export interface EngineChange { id: string; at: string; by: string; kind: string; subject: string; summary: string; details: string[]; }

/** What importing a setup file changes (or changed, when applied). */
export interface EngineImportResult {
  applied: boolean; fileName: string | null; exportedBy: string | null; exportedAt: string | null;
  changes: { kind: string; subject: string; summary: string }[]; warnings: string[]; recalculated: boolean;
}

export interface EngineConfig {
  calculationSource: CalculationSource; updatedBy: string | null; updatedAt: string | null;
  kpis: number; checked: number; matching: number; lastCheckedAt: string | null;
}
