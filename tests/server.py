# Plays the part of GitHub's releases for the update tests: version 99.0 is the file given as argument.
import http.server, os, socketserver, sys
file = sys.argv[1]
class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        if self.path == "/releases/latest":
            self.send_response(302); self.send_header("Location", "/releases/tag/v99.0.0"); self.end_headers()
        elif self.path == "/releases/tag/v99.0.0":
            self.send_response(200); self.send_header("Content-Length", "2"); self.end_headers(); self.wfile.write(b"ok")
        elif self.path == "/releases/download/v99.0.0/" + os.path.basename(file):
            self.send_response(200); self.send_header("Content-Length", str(os.path.getsize(file))); self.end_headers()
            with open(file, "rb") as f: self.wfile.write(f.read())
        else: self.send_error(404)
# Not HTTPServer: it looks up the name of the computer, for which macOS asks a permission.
socketserver.TCPServer.allow_reuse_address = True
socketserver.TCPServer(("127.0.0.1", 8765), Handler).serve_forever()
