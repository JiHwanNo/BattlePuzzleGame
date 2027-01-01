"""AWS SDK의 실제 HTTP 요청을 로컬에서 받아 버킷 동작만 모의한다."""
from hashlib import md5
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from threading import Event, Thread
from urllib.parse import parse_qs, urlsplit
from xml.etree import ElementTree as ET


def object_etag(body):
    """SDK가 단일 파트 다운로드에 대해 검사하는 본문 MD5를 목록과 응답에 동일하게 사용한다."""
    return f'"{md5(body, usedforsecurity=False).hexdigest()}"'


class ReplayBucket:
    def __init__(self):
        self.objects = {}
        self.puts = 0
        self.used_file_key = False
        self.deny = False
        self.put_started = Event()
        self.allow_put = Event()
        self.allow_put.set()
        self.list_started = Event()
        self.allow_list = Event()
        self.allow_list.set()
        self.list_count = 0
        self.list_offsets = []
        self.downloads = 0
        self.server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.server.bucket = self
        self.thread = Thread(target=self.server.serve_forever, daemon=True)
        self.thread.start()
        self.environment = dict(
            ReplayS3__Bucket="test-replays", ReplayS3__Region="ap-northeast-2",
            ReplayS3__CredentialsFile="", ReplayS3__UsbMode="",
            AWS_ENDPOINT_URL_S3=f"http://127.0.0.1:{self.server.server_port}",
            AWS_ACCESS_KEY_ID="local-test", AWS_SECRET_ACCESS_KEY="local-test",
            AWS_EC2_METADATA_DISABLED="true")

    def close(self):
        self.server.shutdown()
        self.server.server_close()
        self.thread.join()


class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, *args):
        pass

    def reply(self, body, status=200, etag=None):
        self.send_response(status)
        if etag:
            self.send_header("ETag", etag)
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Connection", "close")
        self.end_headers()
        self.wfile.write(body)

    def denied(self):
        if self.server.bucket.deny or not self.path.startswith("/test-replays") or not self.headers.get("Authorization"):
            self.reply(b"<Error><Code>AccessDenied</Code></Error>", 403)
            return True
        return False

    def do_DELETE(self):
        if not self.denied():
            key = urlsplit(self.path).path.removeprefix("/test-replays/")
            self.server.bucket.objects.pop(key, None)
            self.reply(b"", 204)

    def do_PUT(self):
        body = self.rfile.read(int(self.headers["Content-Length"]))
        if self.denied():
            return
        self.server.bucket.put_started.set()
        self.server.bucket.allow_put.wait(timeout=5)
        key = urlsplit(self.path).path.removeprefix("/test-replays/")
        self.server.bucket.used_file_key = "Credential=file-test/" in self.headers["Authorization"]
        self.server.bucket.objects[key] = body
        self.server.bucket.puts += 1
        self.reply(b"")

    def do_GET(self):
        if self.denied():
            return
        url = urlsplit(self.path)
        query = parse_qs(url.query)
        objects = self.server.bucket.objects
        if "list-type" in query:
            self.server.bucket.list_count += 1
            self.server.bucket.list_started.set()
            self.server.bucket.allow_list.wait(timeout=5)
            page = ET.Element("ListBucketResult", xmlns="http://s3.amazonaws.com/doc/2006-03-01/")
            keys = sorted(k for k in objects if k.startswith(query["prefix"][0]))
            index = int(query.get("continuation-token", ["0"])[0])
            self.server.bucket.list_offsets.append(index)
            for key in keys[index:index+1]:
                row = ET.SubElement(page, "Contents")
                ET.SubElement(row, "Key").text = key
                ET.SubElement(row, "Size").text = str(len(objects[key]))
                ET.SubElement(row, "ETag").text = object_etag(objects[key])
            more = index + 1 < len(keys)
            ET.SubElement(page, "IsTruncated").text = str(more).lower()
            if more:
                ET.SubElement(page, "NextContinuationToken").text = str(index + 1)
            self.reply(ET.tostring(page))
            return
        key = url.path.removeprefix("/test-replays/")
        if key in objects:
            self.server.bucket.downloads += 1
            body = objects[key]
            self.reply(body, etag=object_etag(body))
        else:
            self.reply(b"<Error><Code>NoSuchKey</Code></Error>", 404)
