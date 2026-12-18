import { Component, DestroyRef, ElementRef, Injector, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, ValidatorFn, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { startWith } from 'rxjs';
import { toApiProblem } from '../../../core/auth/api-problem';
import { ProductAdminService } from '../../../core/staff/product-admin.service';
import {
  MAX_IMAGE_BYTES,
  NewProduct,
  ProductCreated,
  ProductFormOptions,
  UploadedImage,
} from '../../../core/staff/product-admin.model';
import { FORBIDDEN_MESSAGE, isForbidden, StaffRequest } from '../../../core/staff/staff-request';
import { CategoryIcon } from '../../../shared/category-icon/category-icon';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { StaffHero } from '../staff-hero/staff-hero';
import { formatPrice } from '../../../shared/format-price';

type Field = Exclude<keyof NewProduct, 'imageUrl'>;

const FIELD_ORDER: readonly Field[] = [
  'sku', 'name', 'category', 'unitOfMeasure', 'presentation', 'description', 'price', 'stock', 'stockMin',
];
const requiredText: ValidatorFn = ({ value }) =>
  typeof value === 'string' && value.trim() ? null : { required: true };
const wholeNumber: ValidatorFn = ({ value }) =>
  typeof value !== 'string' || !value.trim() || /^\d+$/.test(value.trim()) ? null : { wholeNumber: true };

const MESSAGES: Record<Field, Record<string, string>> = {
  sku: { required: 'El SKU es obligatorio', pattern: 'Usa letras sin tilde, números, guion, guion bajo o punto', maxlength: 'Usa hasta 80 caracteres' },
  name: { required: 'El nombre es obligatorio', maxlength: 'Usa hasta 200 caracteres' },
  description: { maxlength: 'Usa hasta 2000 caracteres' },
  category: { required: 'Elige una categoría' },
  presentation: { maxlength: 'Usa hasta 100 caracteres' },
  unitOfMeasure: { required: 'Elige una unidad de medida' },
  price: { required: 'El precio es obligatorio', wholeNumber: 'Usa pesos enteros, sin puntos ni decimales', min: 'El precio debe ser mayor a 0', max: 'El precio máximo es $99.999.999' },
  stock: { required: 'El stock inicial es obligatorio', wholeNumber: 'Usa un número entero mayor o igual a 0' },
  stockMin: { required: 'El stock crítico es obligatorio', wholeNumber: 'Usa un número entero mayor o igual a 0' },
};

const numberRange = (min: number, max?: number): ValidatorFn => ({ value }) => {
  if (typeof value !== 'string' || !/^\d+$/.test(value.trim())) return null;
  const number = Number(value);
  if (number < min) return { min: true };
  return max !== undefined && number > max ? { max: true } : null;
};

@Component({
  selector: 'app-product-form-page',
  imports: [StaffHero, ReactiveFormsModule, RouterLink, DumboLoader, CategoryIcon],
  templateUrl: './product-form-page.html',
  styleUrls: ['../staff.scss', '../staff-form.scss', './product-form-page.scss'],
})
export class ProductFormPage {
  private readonly products = inject(ProductAdminService);
  private readonly request = inject(StaffRequest);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('confirmation');
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly options = signal<ProductFormOptions | null>(null);
  protected readonly optionsError = signal('');
  protected readonly image = signal<UploadedImage | null>(null);
  protected readonly imageError = signal('');
  protected readonly uploading = signal(false);
  protected readonly step = signal<'form' | 'review'>('form');
  protected readonly draft = signal<NewProduct | null>(null);
  protected readonly submitted = signal(false);
  protected readonly sending = signal(false);
  protected readonly problem = signal('');
  protected readonly serverErrors = signal<Partial<Record<keyof NewProduct, string[]>>>({});
  protected readonly created = signal<ProductCreated | null>(null);
  protected readonly formatPrice = formatPrice;

  protected readonly form = new FormGroup({
    sku: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.pattern(/^\s*[A-Za-z0-9._-]+\s*$/), Validators.maxLength(80)] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(200)] }),
    description: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(2000)] }),
    category: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    presentation: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(100)] }),
    unitOfMeasure: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    price: new FormControl('', { nonNullable: true, validators: [requiredText, wholeNumber, numberRange(1, 99_999_999)] }),
    stock: new FormControl('', { nonNullable: true, validators: [requiredText, wholeNumber, numberRange(0)] }),
    stockMin: new FormControl('', { nonNullable: true, validators: [requiredText, wholeNumber, numberRange(0)] }),
  });

  private readonly values = toSignal(this.form.valueChanges.pipe(startWith(this.form.getRawValue())), {
    initialValue: this.form.getRawValue(),
  });
  protected readonly preview = computed(() => {
    const value = { ...this.form.getRawValue(), ...this.values() };
    const price = /^\d+$/.test(value.price?.trim() ?? '') ? Number(value.price) : null;
    return {
      sku: value.sku?.trim().toUpperCase() || 'SKU',
      name: value.name?.trim() || 'Nombre del producto',
      category: value.category || 'Sin categoría',
      presentation: value.presentation?.trim() || value.unitOfMeasure || 'Presentación',
      price: price !== null && price > 0 ? formatPrice(price) : '$ —',
      stock: value.stock?.trim() ?? '',
      stockMin: value.stockMin?.trim() ?? '',
    };
  });

  constructor() {
    this.loadOptions();
  }

  protected loadOptions() {
    this.optionsError.set('');
    this.options.set(null);
    this.products.options().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: options => this.options.set(options),
      error: error => {
        if (this.request.handleUnauthorized(error)) return;
        this.optionsError.set(isForbidden(error) ? FORBIDDEN_MESSAGE : toApiProblem(error).message);
      },
    });
  }

  protected error(field: Field): string | null {
    const control = this.form.controls[field];
    if (!control.dirty && !control.touched && !this.submitted()) return null;
    const server = this.serverErrors()[field]?.[0];
    if (server) return server;
    if (!control.errors) return null;
    const key = Object.keys(control.errors).find(k => MESSAGES[field][k]) ?? Object.keys(control.errors)[0];
    return MESSAGES[field][key] ?? 'Revisa este dato';
  }

  protected clearServerError(field: keyof NewProduct) {
    if (!this.serverErrors()[field]) return;
    const { [field]: _, ...rest } = this.serverErrors();
    this.serverErrors.set(rest);
  }

  protected pickImage(input: HTMLInputElement) {
    const file = input.files?.[0];
    input.value = '';
    this.uploadImage(file);
  }

  protected dropImage(event: DragEvent) {
    event.preventDefault();
    this.uploadImage(event.dataTransfer?.files[0]);
  }

  private uploadImage(file?: File) {
    if (!file || this.uploading()) return;
    this.imageError.set('');
    this.clearServerError('imageUrl');
    if (!/\.(jpe?g|png)$/i.test(file.name)) {
      this.imageError.set('El archivo debe tener extensión .jpg, .jpeg o .png');
      return;
    }
    if (file.size > MAX_IMAGE_BYTES) {
      this.imageError.set('La imagen supera los 2 MB');
      return;
    }
    this.uploading.set(true);
    this.products.uploadImages([file]).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: result => {
        this.uploading.set(false);
        const uploaded = result.uploaded[0];
        if (uploaded) this.image.set(uploaded);
        else this.imageError.set(result.rejected[0]?.reason ?? 'No pudimos subir la imagen.');
      },
      error: error => {
        this.uploading.set(false);
        if (this.request.handleUnauthorized(error)) return;
        this.imageError.set(isForbidden(error) ? FORBIDDEN_MESSAGE : toApiProblem(error).message);
      },
    });
  }

  protected removeImage() {
    this.image.set(null);
    this.imageError.set('');
  }

  protected review() {
    if (this.uploading()) return;
    this.submitted.set(true);
    const first = FIELD_ORDER.find(field => this.error(field));
    if (first) {
      this.focus(`[data-field="${first}"] :is(input, select, textarea)`);
      return;
    }
    const value = this.form.getRawValue();
    this.problem.set('');
    this.draft.set({
      sku: value.sku.trim().toUpperCase(),
      name: value.name.trim(),
      description: value.description.trim() || null,
      category: value.category,
      presentation: value.presentation.trim() || null,
      unitOfMeasure: value.unitOfMeasure,
      price: Number(value.price),
      stock: Number(value.stock),
      stockMin: Number(value.stockMin),
      imageUrl: this.image()?.imageUrl ?? null,
    });
    this.step.set('review');
    this.focus('#product-review-title');
  }

  protected edit() {
    this.step.set('form');
    this.focus('#product-form-title');
  }

  protected confirmData() {
    if (this.draft() && !this.dialog().nativeElement.open) this.dialog().nativeElement.showModal();
  }

  protected cancelConfirmation(event?: Event) {
    event?.preventDefault();
    if (!this.sending()) this.dialog().nativeElement.close();
  }

  protected save() {
    const draft = this.draft();
    if (!draft || this.sending() || !this.dialog().nativeElement.open) return;
    this.sending.set(true);
    this.products.create(draft).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: product => {
        this.sending.set(false);
        this.dialog().nativeElement.close();
        this.created.set(product);
        this.focus('#product-done-title');
      },
      error: error => {
        this.sending.set(false);
        this.dialog().nativeElement.close();
        if (this.request.handleUnauthorized(error)) return;
        const problem = toApiProblem(error);
        this.serverErrors.set(problem.fieldErrors as Partial<Record<keyof NewProduct, string[]>>);
        const onFields = Object.keys(problem.fieldErrors).length > 0;
        this.problem.set(isForbidden(error) ? FORBIDDEN_MESSAGE : onFields ? '' : problem.message);
        if (this.serverErrors().imageUrl) this.imageError.set(this.serverErrors().imageUrl![0]);
        this.step.set('form');
        const first = FIELD_ORDER.find(field => this.serverErrors()[field]);
        this.focus(first ? `[data-field="${first}"] :is(input, select, textarea)` : '#product-form-title');
      },
    });
  }

  protected addAnother() {
    this.created.set(null);
    this.draft.set(null);
    this.image.set(null);
    this.imageError.set('');
    this.serverErrors.set({});
    this.problem.set('');
    this.submitted.set(false);
    this.form.reset();
    this.step.set('form');
    this.focus('#product-form-title');
  }

  private focus(selector: string) {
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus(), { injector: this.injector });
  }
}
