"""Records a captioned walk-through of the running app.

Needs the API (:5000), the assistant (:8000) and the React client (:5173)
running against an empty database, and an X display to draw on.
Two people are shown side by side by opening the client on two origins
(localhost and 127.0.0.1), so each keeps its own session.
"""

import json
import os
import secrets
import signal
import subprocess
import sys
import threading
import time
import urllib.request
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

from playwright.sync_api import expect, sync_playwright

HERE = Path(__file__).resolve().parent
OUT = Path(os.environ.get("VIDEO_OUT", "demo.mp4"))
SCALE = float(os.environ.get("VIDEO_SCALE", "1.15"))
API = "http://localhost:5000"
LEFT, RIGHT = "http://localhost:5173", "http://127.0.0.1:5173"
STAGE = "http://localhost:9000/stage.html"
PASSWORD = secrets.token_urlsafe(10)
ADMIN, AGENT = "admin@demo.example", "agent@demo.example"
CUSTOMER, EARLIER = "customer@demo.example", "customer2@demo.example"
OUTSIDER = "admin@second.example"

errors = []


def call(method, path, body=None, token=None):
    request = urllib.request.Request(
        API + path,
        method=method,
        data=None if body is None else json.dumps(body).encode(),
        headers={"Content-Type": "application/json"},
    )
    if token:
        request.add_header("Authorization", f"Bearer {token}")
    with urllib.request.urlopen(request, timeout=30) as response:
        raw = response.read()
        return json.loads(raw) if raw else None


class Quiet(SimpleHTTPRequestHandler):
    def log_message(self, *args):
        pass


def serve_stage():
    server = ThreadingHTTPServer(("127.0.0.1", 9000), partial(Quiet, directory=str(HERE)))
    threading.Thread(target=server.serve_forever, daemon=True).start()


class Stage:
    def __init__(self, page):
        self.page = page

    def js(self, code, arg=None):
        return self.page.evaluate(code, arg)

    def wait(self, seconds):
        self.page.wait_for_timeout(int(seconds * 1000))

    def caption(self, text, hold=0.0):
        self.js("text => stage.caption(text)", text)
        if hold:
            self.wait(hold)

    def card(self, title, lines, seconds):
        self.js("a => stage.card(a[0], a[1])", [title, lines])
        self.wait(seconds)

    def layout(self, panes):
        """panes: list of (name, label, url); one or two entries."""
        self.js("panes => stage.layout(panes)", [[n, l, u] for n, l, u in panes])

    def reveal(self):
        self.wait(0.9)
        self.js("() => stage.hideCard()")
        self.wait(0.6)

    def pane(self, name):
        return self.page.frame_locator(f"#{name}")

    def point(self, locator):
        locator.wait_for(state="visible")
        locator.evaluate(
            "el => { const r = el.getBoundingClientRect();"
            " if (r.top < 20 || r.bottom > innerHeight - 20)"
            " el.scrollIntoView({behavior: 'smooth', block: 'center'}); }"
        )
        self.wait(0.45)
        box = locator.bounding_box()
        x, y = box["x"] + min(box["width"] / 2, 160), box["y"] + box["height"] / 2
        self.js("p => stage.move(p[0], p[1])", [x, y])
        self.wait(0.55)

    def click(self, locator):
        self.point(locator)
        self.js("() => stage.tap()")
        locator.click()
        # Park the real pointer so no hover tooltip or link preview is filmed.
        self.page.mouse.move(1, 1)
        self.wait(0.25)

    def type(self, locator, text, delay=28):
        self.click(locator)
        locator.press_sequentially(text, delay=delay)
        self.wait(0.2)

    def choose(self, locator, value):
        self.point(locator)
        self.js("() => stage.tap()")
        locator.select_option(value)
        self.wait(0.3)

    def scroll(self, name, to):
        self.page.frame_locator(f"#{name}").locator("html").evaluate(
            "(el, to) => el.ownerDocument.defaultView.scrollTo({top: to === 'end' ?"
            " el.scrollHeight : to, behavior: 'smooth'})",
            to,
        )
        self.wait(0.7)


def heading(pane, name):
    return pane.get_by_role("heading", name=name)


def sign_in(pane, email):
    pane.get_by_label("Email").fill(email)
    pane.get_by_label("Password").fill(PASSWORD)
    pane.get_by_role("button", name="Log in").click()
    expect(heading(pane, "Dashboard")).to_be_visible()


def story(s, page):
    # 1. A company creates its workspace.
    s.layout([("a", "Admin", f"{LEFT}/register")])
    a = s.pane("a")
    expect(heading(a, "Create your account")).to_be_visible()
    s.caption("Every company creates its own workspace")
    s.reveal()
    s.type(a.get_by_label("Full name"), "Demo Admin")
    s.type(a.get_by_label("Email"), ADMIN)
    s.type(a.get_by_label("Password (at least 8 characters)"), PASSWORD, delay=15)
    s.type(a.get_by_label("Company or workspace name"), "Demo Company")
    s.click(a.get_by_role("button", name="Register"))
    expect(heading(a, "Dashboard")).to_be_visible()
    s.wait(1.0)

    # Colleagues and some earlier tickets are added off camera.
    token = call("POST", "/api/auth/login", {"email": ADMIN, "password": PASSWORD})["accessToken"]
    code = call("GET", "/api/workspace", token=token)["joinCode"]
    agent = call("POST", "/api/auth/register",
                 {"fullName": "Support Agent", "email": AGENT, "password": PASSWORD, "joinCode": code})
    earlier = call("POST", "/api/auth/register",
                   {"fullName": "Customer Two", "email": EARLIER, "password": PASSWORD, "joinCode": code})
    for title, description, priority, category, status in (
        ("Invoice shows the wrong delivery address", "Our old office address is still on it.",
         "Low", "Billing", "Resolved"),
        ("Monthly report export is empty", "The November CSV has headers only.",
         "Medium", "Reports", "InProgress"),
        ("Cannot sign in on the warehouse tablet", "The login button keeps spinning.",
         "High", "Login", "Open"),
    ):
        ticket = call("POST", "/api/tickets", {"title": title, "description": description,
                      "priority": priority, "category": category}, earlier["accessToken"])
        call("PATCH", f"/api/tickets/{ticket['id']}/status", {"status": status}, token)

    # 2. Invite code and roles.
    s.caption("The admin gets an invite code for the team")
    s.click(a.get_by_role("link", name="Team"))
    expect(a.get_by_text(AGENT)).to_be_visible()
    s.point(a.locator(".invite-code"))
    s.wait(1.6)
    s.caption("People join as customers. The admin promotes agents.")
    s.choose(a.get_by_label("Role of Support Agent"), "Agent")
    s.wait(1.6)

    # 3. Agent and customer side by side.
    s.card("Two people, side by side", ["A support agent and a customer"], 1.6)
    forget_sessions_in_frames(s)
    s.layout([("a", "Support agent", f"{LEFT}/login"), ("b", "Customer", f"{RIGHT}/register")])
    a, b = s.pane("a"), s.pane("b")
    sign_in(a, AGENT)
    expect(a.get_by_text("Live updates on")).to_be_visible()
    expect(heading(b, "Create your account")).to_be_visible()
    s.caption("A customer joins with the invite code")
    s.reveal()
    s.click(b.get_by_role("button", name="Join with a code"))
    s.type(b.get_by_label("Full name"), "Customer One")
    s.type(b.get_by_label("Email"), CUSTOMER)
    s.type(b.get_by_label("Password (at least 8 characters)"), PASSWORD, delay=12)
    s.type(b.get_by_label("Invite code (from your workspace admin)"), code, delay=60)
    s.click(b.get_by_role("button", name="Register"))
    expect(heading(b, "Dashboard")).to_be_visible()
    s.wait(1.2)

    # 4. A new ticket reaches the agent live.
    s.caption("The customer raises a ticket")
    s.click(b.get_by_role("link", name="New ticket").first)
    s.type(b.get_by_label("Title"), "Label printer offline since this morning")
    s.type(b.get_by_label("Description"),
           "Shipping labels are not printing at dock 2. We restarted it twice.", delay=14)
    s.type(b.get_by_label("Category (optional)"), "Hardware")
    s.choose(b.get_by_label("Priority"), "Urgent")
    s.click(b.get_by_role("button", name="Create ticket"))
    row = a.get_by_role("link", name="Label printer offline")
    expect(row).to_be_visible()
    s.caption("It appears on the agent's dashboard instantly, no refresh (SignalR)")
    s.point(row)
    s.wait(2.0)

    # 5. Assign and chat.
    s.caption("The agent opens it and takes ownership")
    s.click(row)
    expect(a.get_by_text("Live updates on")).to_be_visible()
    s.click(a.get_by_role("button", name="Assign to me"))
    expect(a.get_by_role("button", name="Unassign me")).to_be_visible()
    s.wait(1.0)
    s.scroll("a", 0)
    expect(b.get_by_text("Live updates on")).to_be_visible()
    s.caption("Typing indicators and messages arrive live")
    reply_b = b.get_by_label("Reply")
    s.click(reply_b)
    reply_b.press_sequentially("The light on the printer is blinking, not solid.", delay=45)
    expect(a.get_by_text("Customer One is typing")).to_be_visible()
    s.point(a.get_by_text("Customer One is typing"))
    s.wait(0.8)
    s.click(b.get_by_role("button", name="Send reply"))
    expect(a.get_by_text("blinking, not solid")).to_be_visible()
    s.wait(1.6)

    # 6. Internal note.
    s.caption("Internal notes are for staff only")
    s.click(a.get_by_label("Internal note (not visible to the customer)"))
    s.type(a.get_by_label("Internal note (staff only)"),
           "The dock 2 switch port was disabled during last night's update.", delay=18)
    s.click(a.get_by_role("button", name="Add note"))
    note = a.locator(".message-internal")
    expect(note).to_be_visible()
    expect(b.get_by_text("switch port was disabled")).to_have_count(0)
    s.point(note)
    s.caption("The customer never sees it")
    s.wait(2.6)

    # 7. Reply and status.
    s.type(a.get_by_label("Reply"), "I have re-enabled the port. Please print a test label.", delay=20)
    s.click(a.get_by_role("button", name="Send reply"))
    expect(b.get_by_text("I have re-enabled the port")).to_be_visible()
    s.scroll("a", 0)
    s.scroll("b", 0)
    expect(b.get_by_text("Waiting on customer").first).to_be_visible()
    s.caption("The reply moves the ticket to 'Waiting on customer' on both screens")
    s.wait(2.6)
    s.caption("The agent marks it resolved and the customer sees it at once")
    s.choose(a.get_by_label("Status"), "Resolved")
    expect(b.locator(".badge-group").get_by_text("Resolved")).to_be_visible()
    s.scroll("a", 0)
    s.wait(2.4)

    # 8. Help assistant.
    s.card("Help assistant", ["Python, Flask and LangChain service"], 1.6)
    s.layout([("b", "Customer", f"{RIGHT}/")])
    b = s.pane("b")
    expect(heading(b, "Dashboard")).to_be_visible()
    s.caption("The assistant answers from the help documents and cites its source")
    s.reveal()
    s.click(b.get_by_role("button", name="Ask assistant"))
    s.click(b.get_by_role("button", name="How do ticket statuses work?"))
    expect(b.get_by_text("tickets.md").first).to_be_visible()
    b.locator(".assistant-messages").evaluate("el => el.scrollTop = 0")
    s.wait(4.0)

    # 9. A second company sees nothing.
    s.card("A second company", ["Same app, separate workspace"], 1.6)
    forget_sessions_in_frames(s)
    call("POST", "/api/auth/register", {"fullName": "Second Admin", "email": OUTSIDER,
         "password": PASSWORD, "workspaceName": "Second Company"})
    s.layout([("a", "Admin of Second Company", f"{RIGHT}/login")])
    a = s.pane("a")
    sign_in(a, OUTSIDER)
    expect(a.get_by_text("No tickets yet")).to_be_visible()
    expect(a.get_by_text("Label printer")).to_have_count(0)
    s.caption("Another company sees none of it: every workspace is isolated")
    s.reveal()
    s.wait(2.4)
    s.click(a.get_by_role("link", name="Team"))
    expect(a.get_by_text(OUTSIDER)).to_be_visible()
    expect(a.get_by_text(CUSTOMER)).to_have_count(0)
    s.wait(2.6)

    s.caption("")
    s.card("SupportDesk AI", [
        "JWT login with refresh-token rotation · tenant isolation · automated tests",
        "github.com/MALIK-ALI777/supportdesk-ai",
        "Built by Malik Ali Hassan",
    ], 5.0)


def forget_sessions_in_frames(s):
    for frame in s.page.frames:
        if frame.url.startswith((LEFT, RIGHT)):
            frame.evaluate("localStorage.clear()")


def open_stage(p):
    """Open Chrome with a 1920x1080 page area and say where it sits on screen."""
    browser = p.chromium.launch(
        channel="chrome",
        headless=False,
        args=[
            "--window-position=0,0", f"--force-device-scale-factor={SCALE}",
            "--hide-scrollbars", "--disable-features=Translate,PasswordLeakDetection",
        ],
        ignore_default_args=["--enable-automation"],
    )
    context = browser.new_context(no_viewport=True, timezone_id="Asia/Karachi", locale="en-GB")
    page = context.new_page()
    page.on("pageerror", lambda error: errors.append(str(error)))
    page.set_default_timeout(20000)
    page.goto(STAGE)

    want_w, want_h = round(1920 / SCALE), round(1080 / SCALE)
    cdp = context.new_cdp_session(page)
    window = cdp.send("Browser.getWindowForTarget")["windowId"]
    size = {"width": want_w, "height": want_h + 90}
    for _ in range(3):
        cdp.send("Browser.setWindowBounds", {"windowId": window, "bounds": {"left": 0, "top": 0, **size}})
        page.wait_for_timeout(500)
        inner = page.evaluate("[innerWidth, innerHeight]")
        size = {"width": size["width"] + want_w - inner[0], "height": size["height"] + want_h - inner[1]}
    geometry = page.evaluate(
        "({x: screenX, y: screenY, ow: outerWidth, oh: outerHeight, iw: innerWidth, ih: innerHeight})")
    left = round((geometry["x"] + (geometry["ow"] - geometry["iw"]) / 2) * SCALE)
    top = round((geometry["y"] + geometry["oh"] - geometry["ih"]) * SCALE)
    print("page", geometry, "grab at", left, top)
    return browser, page, (left, top)


def start_recording(origin):
    return subprocess.Popen([
        "ffmpeg", "-y", "-loglevel", "error", "-f", "x11grab", "-draw_mouse", "0",
        "-framerate", "30", "-video_size", "1920x1080",
        "-i", f"{os.environ['DISPLAY']}+{origin[0]},{origin[1]}",
        "-c:v", "libx264", "-preset", "veryfast", "-crf", "16", "-pix_fmt", "yuv420p", "raw.mp4",
    ])


def stop_recording(recorder):
    recorder.send_signal(signal.SIGINT)
    recorder.wait(timeout=60)


def main():
    serve_stage()
    with sync_playwright() as p:
        browser, page, origin = open_stage(p)
        s = Stage(page)
        s.card("SupportDesk AI", [
            "A multi-tenant support ticket system",
            "React · ASP.NET Core 8 · SQL Server · SignalR · Python",
        ], 0.5)
        recorder = start_recording(origin)
        try:
            s.wait(4.0)
            story(s, page)
        except Exception:
            page.screenshot(path="failure.png")
            raise
        finally:
            stop_recording(recorder)
        browser.close()

    subprocess.run([
        "ffmpeg", "-y", "-loglevel", "error", "-i", "raw.mp4", "-c:v", "libx264",
        "-preset", "slow", "-crf", "24", "-pix_fmt", "yuv420p", "-movflags", "+faststart",
        str(OUT),
    ], check=True)
    assert not errors, errors
    print("recorded", OUT, OUT.stat().st_size, "bytes")


if __name__ == "__main__":
    sys.exit(main())
