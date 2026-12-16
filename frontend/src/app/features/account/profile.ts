import { Component, inject, signal } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { finalize, timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import { SessionService } from '../../core/auth/session.service';

@Component({
  imports: [RouterLink],
  template: `
    <section>
      @if (deleted()) {
        <h1>Cuenta eliminada</h1>
        <p>Cerramos tus sesiones. Para solicitar la restauración, contacta a la tienda.</p>
        <a routerLink="/">Volver al inicio</a>
      } @else if (session.restoring()) {
        <p role="status">Comprobando sesión…</p>
      } @else if (session.current()?.account; as account) {
        @if (account.role === 'Client') {
          <h1>Mi cuenta</h1>
          <h2>{{ account.firstName }} {{ account.lastName }}</h2>
          <p>{{ account.email }}</p>
          <p>{{ account.phone }}</p>
          <hr>
          <h2>Eliminar mi cuenta</h2>
          <p>Revisa qué pasará con tu carrito y tus compras antes de confirmar.</p>
          <button class="danger" (click)="error.set(''); finalStep.set(false); modal.showModal()">Eliminar mi cuenta</button>
          <dialog #modal aria-labelledby="delete-title" (cancel)="busy() && $event.preventDefault()">
            <h2 id="delete-title" aria-live="polite">{{ finalStep() ? '¿Confirmas la eliminación?' : 'Antes de eliminar tu cuenta' }}</h2>
            <strong>{{ account.email }}</strong>
            <p>Se cerrarán tus sesiones y se vaciará el carrito. Conservaremos tus pedidos y comprobantes. Tu correo seguirá reservado y solo la tienda podrá restaurar la cuenta.</p>
            @if (error()) { <p role="alert">{{ error() }}</p> }
            <footer>
              <button autofocus [disabled]="busy()" (click)="modal.close()">Cancelar</button>
              @if (!finalStep()) {
                <button (click)="finalStep.set(true)">Continuar</button>
              } @else {
                <button class="danger" [disabled]="busy()" (click)="remove(modal)">{{ busy() ? 'Eliminando…' : 'Sí, eliminar mi cuenta' }}</button>
              }
            </footer>
          </dialog>
        } @else { <a routerLink="/">Volver a la tienda</a> }
      } @else { <a routerLink="/login">Iniciar sesión</a> }
    </section>
  `,
  styles: `
    section,dialog{background:white;color:#103b2b;border:1px solid #dce7db;border-radius:22px;padding:clamp(20px,4vw,40px);overflow-wrap:anywhere;box-sizing:border-box}
    section{max-width:640px;margin:3rem auto}
    dialog{width:min(480px,94vw);margin:auto}
    dialog::backdrop{background:#092f24a6}
    h1,h2{margin:0 0 1rem;letter-spacing:-.03em} h2{font-size:1.25rem}
    p{line-height:1.55} hr{border:0;border-top:1px solid #dce7db;margin:2rem 0}
    footer{display:flex;gap:12px;flex-wrap:wrap}
    button,a{color:#135537;font:inherit;font-weight:700}
    button{background:#e5f2e4;border:0;border-radius:30px;padding:12px 18px;cursor:pointer}
    button:hover{filter:brightness(.95)} button:disabled{opacity:.65;cursor:wait}
    .danger,[role=alert]{color:#98271e} .danger{background:#fff0ed}
    footer .danger{color:white;background:#98271e}
  `,
})
export class Profile {
  protected readonly session = inject(SessionService);
  private readonly http = inject(HttpClient);
  protected readonly finalStep = signal(false);
  protected readonly busy = signal(false);
  protected readonly deleted = signal(false);
  protected readonly error = signal('');

  protected remove(modal: HTMLDialogElement) {
    const user = this.session.current();
    if (!this.finalStep() || this.busy() || user?.account.role !== 'Client') return;
    this.busy.set(true);
    this.error.set('');
    this.http.delete(environment.apiBaseUrl + '/auth/me', {
      headers: { Authorization: 'Bearer ' + user.accessToken },
    }).pipe(timeout(15000), finalize(() => this.busy.set(false))).subscribe({
      next: () => {
        modal.close();
        this.deleted.set(true);
        this.session.signOut();
      },
      error: (err: HttpErrorResponse) => {
        if (err.status === 401) {
          modal.close();
          this.session.signOut();
          return;
        }
        this.finalStep.set(false);
        this.error.set(err.error?.code === 'PURCHASE_IN_PROGRESS'
          ? 'Hay una compra pendiente. Espera a que se resuelva antes de eliminar tu cuenta.'
          : 'No pudimos confirmar la eliminación. Actualiza la página para verificar tu cuenta.');
      },
    });
  }
}
