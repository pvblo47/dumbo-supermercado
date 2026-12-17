"""Ensayo en un clúster efímero. Ejecutar desde la raíz tras compilar Release."""
import json
import os
import secrets
import socket
import subprocess
import tempfile
import time
from pathlib import Path
from unittest.mock import patch
from urllib.request import urlopen, Request

import cargar as c


def checked(*args):
    subprocess.run(args, stdout=subprocess.DEVNULL, check=True)


def port():
    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 0))
        return str(sock.getsockname()[1])


def q(sql):
    return c.query(c.TARGET, sql)


def snapshot():
    tables = q("SELECT tablename FROM pg_tables WHERE schemaname='public' ORDER BY 1").splitlines()
    return q(' UNION ALL '.join(f"""SELECT md5(coalesce(string_agg(row_to_json(t)::text,'|' ORDER BY row_to_json(t)::text),''))
                  FROM public."{table}" t""" for table in tables))


def reject(sql, message):
    before = snapshot()
    try:
        q(sql)
    except subprocess.CalledProcessError:
        assert before == snapshot(), message
        print('OK rechazo y datos intactos:', message)
        return
    raise AssertionError(message)


def api(root, passwords):
    address = 'http://127.0.0.1:' + port()
    env = dict(os.environ, ASPNETCORE_URLS=address, ASPNETCORE_CONTENTROOT=str(root),
               DOTNET_ENVIRONMENT='Development', Resend__ApiKey=' ', Webpay__ApiKey=' ',
               Webpay__EnableStart='false', Jwt__Key=secrets.token_hex(48),
               ConnectionStrings__Dumbo=os.environ['DUMBO_DEMO_DB'].replace('dumbo_demo_h3', c.TARGET))
    process = subprocess.Popen(['dotnet', 'backend/src/Dumbo.Api/bin/Release/net10.0/Dumbo.Api.dll'],
                               env=env, stdout=subprocess.DEVNULL)
    try:
        for _ in range(30):
            try:
                with urlopen(address+'/api/health/ready', timeout=2) as response:
                    if response.status == 200:
                        break
            except OSError:
                time.sleep(.3)
        for name, role, pwd in zip(['ana','bruno','carla','dario'], ['Client','Client','Worker','Admin'], passwords):
            body = json.dumps(dict(email=name+'.h3@example.invalid',password=pwd)).encode()
            with urlopen(Request(address+'/api/auth/login', body, {'Content-Type':'application/json'}),timeout=10) as r:
                session = json.load(r)
                assert session['account']['role'] == role
            if role == 'Client':
                with urlopen(Request(address+'/api/cart',headers={'Authorization':'Bearer '+session['accessToken']})) as r:
                    assert r.status == 200 and not json.load(r).get('activeOrderId')
        print('OK API real: 4 accesos, roles y 2 carritos')
    finally:
        process.terminate()
        process.wait(timeout=10)


def tests(root):
    c.DOCKER = []
    c.run('createdb','dumbo_demo_h3')
    checked('dotnet','deploy/SeederH3/bin/Release/net10.0/SeederH3.dll')
    c.run('createdb', '-T', 'dumbo_demo_h3', c.TARGET)
    # Esta limpieza solo ocurre dentro del clúster local recién creado.
    q("""TRUNCATE purchase_order_lines, purchase_orders, cart_items, email_outbox;
       DELETE FROM users WHERE role<>1;
       DELETE FROM products WHERE sku NOT IN ('DEMO-MANZANA','DEMO-PAN','DEMO-LECHE','DEMO-ARROZ');
       UPDATE products SET image_url=NULL,stock_min=0;""")
    assert q('SELECT count(*) FROM users')=='2'
    assert q('SELECT count(*) FROM products')=='4'
    version = int(q("SELECT current_setting('server_version_num')::int/10000"))
    print('PostgreSQL',q('SHOW server_version'))
    pwd = ['Demo!9a'+secrets.token_hex(10) for _ in range(4)]
    sql = c.render(c.TARGET, pwd)
    before = snapshot()
    c.execute(root, major=version)
    assert snapshot() == before
    with patch.object(c,'credentials',return_value=pwd), patch('builtins.input',return_value='NO'):
        cancel = root/'cancel'
        cancel.mkdir()
        try:
            c.execute(cancel,True,major=version)
        except SystemExit as exc:
            assert str(exc)=='Cancelado.'
        else:
            raise AssertionError('No canceló')
        assert snapshot()==before
    print('OK cancelación')
    reject(c.render(c.TARGET,pwd,'0'*32),'cambio desde el respaldo')
    print('OK ensayo doble y respaldo sin cambios en origen')
    reject(c.render('otra',pwd),'destino incorrecto')
    reject(sql.replace('20261119044839_CrearCuentas','inexistente'),'historial diferente')
    reject(sql.replace('BEGIN;', "BEGIN; UPDATE users SET email='carla.h3@example.invalid' WHERE first_name='Ana';"),'correo ocupado')
    reject(sql.replace('BEGIN;', "BEGIN; UPDATE products SET name='otro';"),'SKU ocupado')
    reject(sql.replace('COMMIT;', 'SELECT 1/0; COMMIT;'),'fallo al final de la carga')
    c.run('createdb','-T', c.TARGET,'con_foto')
    c.query('con_foto',"UPDATE products SET image_url='/propia.jpg',stock_min=12,stock=41,price=999 WHERE sku='DEMO-PAN';")
    c.query('con_foto', c.render('con_foto', pwd))
    assert c.query('con_foto',"SELECT image_url,stock_min,stock,price::int FROM products WHERE sku='DEMO-PAN'")=='/propia.jpg|12|41|999'
    print('OK foto, stock, mínimo y precio personalizados')
    clients = q('SELECT * FROM users ORDER BY id')
    products = q('SELECT id,sku,price,stock,stock_min FROM products ORDER BY id')
    with patch.object(c,'credentials',return_value=pwd), patch('builtins.input',return_value='APLICAR DUMBO'):
        final = root/'final'
        final.mkdir()
        c.execute(final,True,major=version)
    assert clients == q("SELECT * FROM users WHERE email NOT LIKE '%.h3@example.invalid' ORDER BY id")
    assert products == q('SELECT id,sku,price,stock,stock_min FROM products ORDER BY id LIMIT 4')
    assert q("""SELECT count(*),count(image_url),sum(stock) FROM products""")=='40|10|585'
    assert q("SELECT count(*),sum(total)::int FROM purchase_orders WHERE payment_state=2")=='5|38050'
    assert q("SELECT sum(quantity) FROM purchase_order_lines l JOIN purchase_orders o ON l.order_id=o.id WHERE payment_state=2")=='25'
    assert q('SELECT count(*) FROM email_outbox')=='0'
    assert q('SELECT count(*) FROM users')=='6'
    assert q('SELECT count(*) FROM purchase_orders WHERE reservation_released_at IS NULL')=='0'
    for photo in q('SELECT image_url FROM products WHERE image_url IS NOT NULL').splitlines():
        assert (Path('frontend/public')/photo.lstrip('/')).is_file()
    print('OK 10 imágenes del frontend y cero reservas pendientes')
    before = snapshot()
    q(c.render(c.TARGET, pwd[::-1]))
    assert snapshot()==before
    output = q((c.HERE/'verificar.sql').read_text(encoding='utf-8'))
    assert '7|5|38050' in output and '|5|25|38050' in output
    print('OK informe SQL y restauración independiente del respaldo final')
    c.run('createdb','-T','template0','rollback_check')
    c.run('pg_restore','--exit-on-error','-d','rollback_check',data=(final/'dumbo.dump').read_bytes())
    assert c.query('rollback_check','SELECT count(*) FROM users')=='2'
    assert c.query('rollback_check','SELECT count(*) FROM products')=='4'
    assert c.query('rollback_check','SELECT count(*) FROM purchase_orders')=='0'
    assert q("SELECT count(*) FROM pg_database WHERE datname LIKE 'dumbo_h3_trial_%'")=='0'
    reject(sql.replace('BEGIN;', 'BEGIN; UPDATE purchase_orders SET total=1;'),'pedidos alterados')
    print('OK totales, conservación, idempotencia y cola vacía')
    api(root,pwd)


if __name__ == '__main__':
    if not __debug__:
        raise SystemExit('Usar Python sin -O')
    with tempfile.TemporaryDirectory(prefix='h3-carga-') as tmp:
        root = Path(tmp)
        pg = root/'pg'
        p = port()
        os.environ.update(PGHOST='127.0.0.1', PGPORT=p, PGUSER=c.OWNER, PGPASSWORD=secrets.token_hex(32),
                          DUMBO_DEMO_PASSWORD=secrets.token_hex(16),
                          DUMBO_DEMO_DB=f'Host=127.0.0.1;Port={p};Username={c.OWNER};Database=dumbo_demo_h3')
        key = root/'init'
        key.write_text(os.environ['PGPASSWORD']+'\n')
        checked('initdb','-D',pg,'-U',c.OWNER,'-A','scram-sha-256','--pwfile='+str(key),'-E','UTF8','--locale=C')
        key.unlink()
        checked('pg_ctl','-D',pg,'-l',root/'db.log','-o',f'-h 127.0.0.1 -p {p}','-w','start')
        try:
            tests(root)
        finally:
            checked('pg_ctl','-D',pg,'-w','stop')
