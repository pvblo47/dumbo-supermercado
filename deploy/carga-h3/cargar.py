"""Carga de demostración exclusiva de Dumbo-BD. Sin paquetes externos."""
import argparse
import base64
import getpass
import hashlib
import os
from pathlib import Path
import secrets
import socket
import struct
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
TARGET = 'dumbo'
DOCKER = ['docker', 'exec', '-i', '-e', 'PGCLIENTENCODING=UTF8', 'dumbo-db-dev-db-1']
OWNER = 'dumbo_admin'
# Contenido de las tablas afectadas, sin imprimir filas, correos ni hashes de claves.
FINGERPRINT = 'SELECT md5(' + " || ':' || ".join(
    f"(SELECT coalesce(string_agg(md5(to_jsonb(t)::text), '' ORDER BY {key}), '') FROM public.{table} t)"
    for table, key in [('users', 'id'), ('products', 'id'), ('purchase_orders', 'id'),
                       ('purchase_order_lines', 'order_id,product_id')]) + ')'


def run(tool, *args, data=None, output=None):
    return subprocess.run([*DOCKER, tool, '-U', OWNER, *args], input=data,
                          stdout=output or subprocess.PIPE, check=True).stdout


def query(db, sql):
    return run('psql', '-X', '-qAt', '-v', 'ON_ERROR_STOP=1', '-d', db,
               data=sql.encode()).decode().strip()


def identity(password):
    # ASP.NET Core Identity v3, HMAC-SHA512, sal individual.
    salt = os.urandom(16)
    key = hashlib.pbkdf2_hmac('sha512', password.encode(), salt, 100000, 32)
    return base64.b64encode(b'\x01' + struct.pack('>III', 2, 100000, 16) + salt + key).decode()


def render(db, passwords, expected=None):
    catalog = HERE / 'catalogo-demo.sql'
    if not catalog.exists():
        catalog = HERE.parent / 'catalogo-demo.sql'
    source = catalog.read_text(encoding='utf-8')
    values = source.split('VALUES\n', 1)[1].split('\nON CONFLICT', 1)[0]
    sql = (HERE / 'carga.sql').read_text(encoding='utf-8')
    sql = sql.replace('__DATABASE__', db).replace('__CATALOG__', values)
    guard = ''
    if expected:
        guard = f"""DO $$ BEGIN IF ({FINGERPRINT}) IS DISTINCT FROM '{expected}' THEN
            RAISE EXCEPTION 'Los datos cambiaron desde el respaldo. Repetir ensayo';
        END IF; END $$;"""
    sql = sql.replace('__GUARD__', guard)
    for n, password in enumerate(passwords, 1):
        sql = sql.replace(f'__HASH{n}__', identity(password))
    return sql


def credentials():
    values = [secrets.token_urlsafe(32) for _ in range(2)]
    for user in ('Carla (trabajadora)', 'Dario (administrador)'):
        password = getpass.getpass(f'Clave privada para {user}: ')
        if len(password) < 14 or password in values or password != getpass.getpass('Repite la clave: '):
            raise SystemExit('Usa claves distintas de al menos 14 caracteres y confirma cada una.')
        values.append(password)
    return values


def execute(directory, apply=False, *, major=17):
    info = query(TARGET, """SELECT current_database(),current_user,pg_is_in_recovery(),
                    current_setting('server_version_num')::int/10000""")
    if info != f'{TARGET}|{OWNER}|f|{major}':
        raise SystemExit('Se requiere la primaria PostgreSQL 17 de Dumbo.')
    backup = directory / 'dumbo.dump'
    with backup.open('xb') as out:
        run('pg_dump', '-Fc', '-d', TARGET, output=out)
    archive = backup.read_bytes()
    digest = hashlib.sha256(archive).hexdigest()
    (directory / 'SHA256SUMS').write_text(f'{digest}  dumbo.dump\n')
    print('Respaldo privado:', backup, digest, flush=True)
    trial = 'dumbo_h3_trial_' + secrets.token_hex(8)
    run('createdb', '-T', 'template0', trial)
    try:
        run('pg_restore', '--exit-on-error', '-d', trial, data=archive)
        expected = query(trial, FINGERPRINT)
        if expected != query(TARGET, FINGERPRINT):
            raise SystemExit('La copia difiere de la principal. Detener escrituras y volver a ensayar.')
        for _ in range(2):
            print(query(trial, render(trial, [secrets.token_urlsafe(32) for _ in range(4)])))
            current = query(trial, FINGERPRINT)
            if _ == 1 and current != previous:
                raise SystemExit('La segunda carga cambió datos. No continuar.')
            previous = current
        print('Restauración y ensayo doble correctos.')
    finally:
        run('dropdb', trial)
    if not apply:
        print('La base principal quedó sin modificaciones.')
        return
    existing = query(TARGET, "SELECT count(*) FROM public.users WHERE id='d00b0000-0000-4000-8000-000000000003'")
    if existing != '0':
        print('Se conservarán las claves existentes.')
        passwords = [secrets.token_urlsafe(32) for _ in range(4)]
    else:
        passwords = credentials()
    if input('Escribe APLICAR DUMBO para confirmar la carga en la principal: ') != 'APLICAR DUMBO':
        raise SystemExit('Cancelado.')
    print(query(TARGET, render(TARGET, passwords, expected)))
    print('Transacción confirmada. Verifica réplica, roles y catálogo.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--aplicar', action='store_true')
    args = parser.parse_args()
    if socket.gethostname().split('.')[0] != 'dumbo-bd' or not Path('/etc/os-release').is_file():
        sys.exit('Ejecutar solo en dumbo-bd.')
    if args.aplicar and not sys.stdin.isatty():
        sys.exit('Usa una terminal interactiva.')
    os.umask(0o077)
    folder = Path.home() / 'dumbo-backups'
    folder.mkdir(exist_ok=True)
    execute(Path(tempfile.mkdtemp(prefix='pre-carga-h3-', dir=folder)), args.aplicar)
