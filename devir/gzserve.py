import http.server, sys, functools
class H(http.server.SimpleHTTPRequestHandler):
    def end_headers(s):
        p = s.path.split('?')[0]
        if p.endswith('.gz'): s.send_header('Content-Encoding','gzip')
        elif p.endswith('.br'): s.send_header('Content-Encoding','br')
        s.send_header('Cache-Control','no-store'); super().end_headers()
    def guess_type(s,p):
        if p.endswith(('.wasm.gz', '.wasm.br')): return 'application/wasm'
        if p.endswith(('.js.gz', '.js.br')): return 'application/javascript'
        if p.endswith(('.data.gz', '.data.br')): return 'application/octet-stream'
        return super().guess_type(p)
http.server.ThreadingHTTPServer(('127.0.0.1',8765),functools.partial(H,directory=sys.argv[1])).serve_forever()
