"""Arranque rápido do Python (v1.31.0). A biblioteca padrão vem num zip só com código-fonte, por isso o Python volta a compilar cada módulo
em cada arranque. Aqui fica uma cópia extraída, que o Python compila uma vez e reutiliza. Se algo falhar, usa-se o zip como antes."""
import sys, os


def preparar():
    z = next((p for p in sys.path if p.lower().endswith('.zip') and os.path.isfile(p)), None)
    if not z: return
    e = os.stat(z); base = os.path.join(os.path.dirname(os.path.abspath(__file__)), '__pycache__'); d = os.path.join(base, f'stdlib-{sys.version_info[0]}{sys.version_info[1]}-{e.st_size}-{int(e.st_mtime)}')
    if not os.path.isdir(d):
        import zipfile, shutil
        t = f'{d}.{os.getpid()}.tmp'
        try:
            with zipfile.ZipFile(z) as f: f.extractall(t)
            os.rename(t, d)              # só aparece quando está completa
        except OSError: shutil.rmtree(t, ignore_errors=True)
    if os.path.isdir(d): sys.path.insert(sys.path.index(z), d)


try: preparar()
except Exception as e: print('arranque:', e, file=sys.stderr)
