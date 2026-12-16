import { HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, ElementRef, Injector, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { concatMap, from, Subscription } from 'rxjs';
import { toApiProblem } from '../../../core/auth/api-problem';
import {
  ImportReport,
  MAX_IMAGE_BYTES,
  MAX_IMAGES_PER_UPLOAD,
  MAX_IMPORT_BYTES,
  RejectedImage,
  TemplateFormat,
  UploadedImage,
} from '../../../core/staff/product-admin.model';
import { ProductAdminService } from '../../../core/staff/product-admin.service';
import { FORBIDDEN_MESSAGE, isForbidden, StaffRequest } from '../../../core/staff/staff-request';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { CountUp } from '../motion/count-up.directive';
import { SlidingChips } from '../motion/sliding-chips.directive';
import { StaffHero } from '../staff-hero/staff-hero';

type Phase = 'idle' | 'validating' | 'report' | 'importing' | 'done';

const ROW_LABEL = 'Fila completa';

@Component({
  selector: 'app-product-import-page',
  imports: [StaffHero, RouterLink, DumboLoader, SlidingChips, CountUp],
  templateUrl: './product-import-page.html',
  styleUrls: ['../staff.scss', '../staff-form.scss', './product-import-page.scss'],
})
export class ProductImportPage {
  private readonly products = inject(ProductAdminService);
  private readonly request = inject(StaffRequest);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('confirmation');
  private running?: Subscription;
  private imageRun?: Subscription;

  protected readonly stage = computed(() => this.phase() === 'done' ? 3 :
    this.report()?.valid ? 2 : this.file() ? 1 : 0);

  protected readonly rowLabel = ROW_LABEL;
  protected readonly downloading = signal<TemplateFormat | null>(null);
  protected readonly templateError = signal('');

  protected readonly file = signal<File | null>(null);
  protected readonly dragging = signal(false);
  protected readonly phase = signal<Phase>('idle');
  protected readonly report = signal<ImportReport | null>(null);
  protected readonly rejectedOnImport = signal(false);
  protected readonly fileProblem = signal('');
  protected readonly imported = signal(0);
  protected readonly column = signal<string | null>(null);

  protected readonly uploadedImages = signal<UploadedImage[]>([]);
  protected readonly rejectedImages = signal<RejectedImage[]>([]);
  protected readonly imageProgress = signal<{ done: number; total: number } | null>(null);
  protected readonly imageProblem = signal('');

  protected readonly columns = computed(() => {
    const counts = new Map<string, number>();
    for (const error of this.report()?.errors ?? []) {
      const key = error.column ?? ROW_LABEL;
      counts.set(key, (counts.get(key) ?? 0) + 1);
    }
    return [...counts].map(([name, count]) => ({ name, count }));
  });
  protected readonly visibleErrors = computed(() => {
    const errors = this.report()?.errors ?? [];
    const column = this.column();
    return column ? errors.filter(error => (error.column ?? ROW_LABEL) === column) : errors;
  });
  protected readonly affectedRows = computed(() => new Set(this.report()?.errors.map(error => error.row)).size);
  protected readonly hiddenErrors = computed(() => {
    const report = this.report();
    return report ? Math.max(0, report.totalErrors - report.errors.length) : 0;
  });

  constructor() {
    this.destroyRef.onDestroy(() => {
      this.running?.unsubscribe();
      this.imageRun?.unsubscribe();
    });
  }

  protected download(format: TemplateFormat) {
    if (this.downloading()) return;
    this.downloading.set(format);
    this.templateError.set('');
    this.products.downloadTemplate(format).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: blob => {
        this.downloading.set(null);
        saveBlob(blob, `plantilla-productos.${format}`);
      },
      error: error => {
        this.downloading.set(null);
        if (this.request.handleUnauthorized(error)) return;
        this.templateError.set(isForbidden(error) ? FORBIDDEN_MESSAGE : 'No pudimos descargar la plantilla. Intenta nuevamente.');
      },
    });
  }

  protected pickImages(input: HTMLInputElement) {
    const files = Array.from(input.files ?? []);
    input.value = '';
    if (!files.length || this.imageProgress()) return;

    const local: RejectedImage[] = [];
    const accepted: File[] = [];
    for (const file of files) {
      if (!/\.(jpe?g|png)$/i.test(file.name)) {
        local.push({ originalName: file.name, code: 'INVALID_IMAGE_NAME', reason: 'El archivo debe tener extensión .jpg, .jpeg o .png' });
      } else if (file.size > MAX_IMAGE_BYTES) {
        local.push({ originalName: file.name, code: 'IMAGE_TOO_LARGE', reason: 'La imagen supera los 2 MB' });
      } else {
        accepted.push(file);
      }
    }
    this.imageProblem.set('');
    this.rejectedImages.update(list => [...local, ...list]);
    if (!accepted.length) return;

    const batches: File[][] = [];
    for (let i = 0; i < accepted.length; i += MAX_IMAGES_PER_UPLOAD) batches.push(accepted.slice(i, i + MAX_IMAGES_PER_UPLOAD));
    this.imageProgress.set({ done: 0, total: accepted.length });

    this.imageRun = from(batches).pipe(concatMap(batch => this.products.uploadImages(batch))).subscribe({
      next: result => {
        this.uploadedImages.update(list => [...result.uploaded, ...list]);
        this.rejectedImages.update(list => [...result.rejected, ...list]);
        this.imageProgress.update(progress => progress && {
          ...progress,
          done: progress.done + result.uploaded.length + result.rejected.length,
        });
      },
      error: error => {
        this.imageProgress.set(null);
        if (this.request.handleUnauthorized(error)) return;
        this.imageProblem.set(isForbidden(error) ? FORBIDDEN_MESSAGE : toApiProblem(error).message);
      },
      complete: () => this.imageProgress.set(null),
    });
  }

  protected copyNames() {
    const names = this.uploadedImages().map(image => image.fileName).join('\n');
    void navigator.clipboard?.writeText(names);
  }

  protected onDrag(event: DragEvent, active: boolean) {
    event.preventDefault();
    if (this.busy()) return;
    this.dragging.set(active);
  }

  protected onDrop(event: DragEvent) {
    event.preventDefault();
    this.dragging.set(false);
    const file = event.dataTransfer?.files?.[0];
    if (file && !this.busy()) this.select(file);
  }

  protected pickFile(input: HTMLInputElement) {
    const file = input.files?.[0];
    input.value = '';
    if (file && !this.busy()) this.select(file);
  }

  protected busy() {
    return this.phase() === 'validating' || this.phase() === 'importing';
  }

  protected reset() {
    if (this.busy()) return;
    this.file.set(null);
    this.report.set(null);
    this.fileProblem.set('');
    this.phase.set('idle');
    this.column.set(null);
  }

  protected validate() {
    const file = this.file();
    if (!file || this.busy()) return;
    this.phase.set('validating');
    this.fileProblem.set('');
    this.report.set(null);
    this.column.set(null);
    this.running = this.products.validateImport(file).subscribe({
      next: report => {
        this.rejectedOnImport.set(false);
        this.report.set(report);
        this.phase.set('report');
        this.focus('#import-result-title');
      },
      error: error => this.fail(error),
    });
  }

  protected askConfirmation() {
    if (this.report()?.valid && !this.dialog().nativeElement.open) this.dialog().nativeElement.showModal();
  }

  protected cancelConfirmation(event?: Event) {
    event?.preventDefault();
    if (this.phase() !== 'importing') this.dialog().nativeElement.close();
  }

  protected confirmImport() {
    const file = this.file();
    if (!file || this.busy() || !this.dialog().nativeElement.open) return;
    this.phase.set('importing');
    this.running = this.products.confirmImport(file).subscribe({
      next: imported => {
        this.dialog().nativeElement.close();
        this.imported.set(imported);
        this.phase.set('done');
        this.focus('#import-done-title');
      },
      error: error => {
        this.dialog().nativeElement.close();
        if (error instanceof HttpErrorResponse && error.status === 422 && error.error && Array.isArray(error.error.errors)) {
          this.rejectedOnImport.set(true);
          this.report.set(error.error as ImportReport);
          this.column.set(null);
          this.phase.set('report');
          this.focus('#import-result-title');
          return;
        }
        this.fail(error, true);
      },
    });
  }

  protected startOver() {
    this.imported.set(0);
    this.reset();
  }

  protected downloadErrors() {
    const report = this.report();
    const file = this.file();
    if (!report) return;
    const lines = ['Fila;Columna;Motivo', ...report.errors.map(error =>
      [error.row, error.column ?? ROW_LABEL, error.reason].map(csvCell).join(';'))];
    const base = file?.name.replace(/\.[^.]+$/, '') || 'carga';
    saveBlob(new Blob(['﻿' + lines.join('\r\n')], { type: 'text/csv;charset=utf-8' }), `errores-${base}.csv`);
  }

  protected formatSize(bytes: number) {
    return bytes < 1024 * 1024 ? `${Math.max(1, Math.round(bytes / 1024))} KB` : `${(bytes / 1024 / 1024).toFixed(1)} MB`;
  }

  private select(file: File) {
    this.report.set(null);
    this.column.set(null);
    this.phase.set('idle');
    if (!/\.(xlsx|csv)$/i.test(file.name)) {
      this.file.set(null);
      this.fileProblem.set('El archivo debe ser .xlsx o .csv. Descarga la plantilla si no la tienes.');
      return;
    }
    if (file.size > MAX_IMPORT_BYTES) {
      this.file.set(null);
      this.fileProblem.set('El archivo supera los 5 MB. Divide la carga en archivos más pequeños.');
      return;
    }
    this.fileProblem.set('');
    this.file.set(file);
  }

  private fail(error: unknown, whileImporting = false) {
    this.phase.set('idle');
    if (this.request.handleUnauthorized(error)) return;
    if (isForbidden(error)) {
      this.fileProblem.set(FORBIDDEN_MESSAGE);
      return;
    }
    const problem = toApiProblem(error);
    const network = !(error instanceof HttpErrorResponse) || error.status === 0 || error.status >= 500;
    this.fileProblem.set(whileImporting && network
      ? `${problem.message} No sabemos si la carga alcanzó a guardarse: vuelve a validar el archivo antes de reintentar.`
      : problem.message);
  }

  private focus(selector: string) {
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus(), { injector: this.injector });
  }
}

function csvCell(value: string | number) {
  const text = String(value);
  return /[;"\r\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
}

function saveBlob(blob: Blob, name: string) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
