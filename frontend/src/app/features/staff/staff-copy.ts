import { AccountStatus } from '../../core/auth/account.model';
import { AccountAction, ManagedKind } from '../../core/staff/managed-accounts.service';

export interface KindCopy {
  title: string;
  singular: string;
  plural: string;
  lead: string;
  notFound: string;
}

export const KIND_COPY: Record<ManagedKind, KindCopy> = {
  clients: {
    title: 'Clientes',
    singular: 'cliente',
    plural: 'clientes',
    lead: 'Registra, edita, habilita o deshabilita las cuentas de clientes de la tienda.',
    notFound: 'CLIENT_NOT_FOUND',
  },
  workers: {
    title: 'Trabajadores',
    singular: 'trabajador',
    plural: 'trabajadores',
    lead: 'Administra las cuentas del personal de la tienda. Solo el administrador ve esta sección.',
    notFound: 'WORKER_NOT_FOUND',
  },
};

export const STATUS_LABEL: Record<AccountStatus, string> = {
  PendingActivation: 'Pendiente de activación',
  Active: 'Activa',
  Disabled: 'Deshabilitada',
  Deleted: 'Eliminada',
};

export interface ActionCopy {
  verb: string;
  button: string;
  working: string;
  done: string;
  effects: (singular: string) => string[];
}

export const ACTION_COPY: Record<AccountAction, ActionCopy> = {
  disable: {
    verb: 'deshabilitar',
    button: 'Sí, deshabilitar',
    working: 'Deshabilitando…',
    done: 'quedó deshabilitada',
    effects: () => [
      'Pierde el acceso al instante: sus sesiones abiertas dejan de servir.',
      'Si intenta iniciar sesión verá el mensaje «Usuario deshabilitado».',
      'Puedes volver a habilitarla cuando quieras.',
    ],
  },
  enable: {
    verb: 'habilitar',
    button: 'Sí, habilitar',
    working: 'Habilitando…',
    done: 'quedó habilitada',
    effects: () => [
      'Si ya tenía contraseña, vuelve a quedar activa y debe iniciar sesión de nuevo.',
      'Si nunca se activó, queda pendiente y se le reenvía el enlace de activación.',
    ],
  },
  delete: {
    verb: 'eliminar',
    button: 'Sí, eliminar',
    working: 'Eliminando…',
    done: 'quedó eliminada',
    effects: singular => [
      'Pierde el acceso y sale del listado vigente.',
      'El correo sigue reservado: no se puede usar para otra cuenta.',
      `Podrás restaurarla desde «Eliminados»; volverá como ${singular} deshabilitado.`,
    ],
  },
  restore: {
    verb: 'restaurar',
    button: 'Sí, restaurar',
    working: 'Restaurando…',
    done: 'se restauró como deshabilitada',
    effects: () => [
      'Vuelve al listado vigente como cuenta deshabilitada.',
      'Para que pueda entrar, después tendrás que habilitarla.',
    ],
  },
};
