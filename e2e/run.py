"""End-to-end check of the whole app in a real browser.

Expects the API (:5000), the assistant (:8000) and the React client (:5173)
to be running against an empty database. Fills it with demo data, checks
live updates between two signed-in people, and saves screenshots.
"""

import json
import os
import secrets
import urllib.request
from pathlib import Path

from playwright.sync_api import expect, sync_playwright

API = "http://localhost:5000"
APP = "http://localhost:5173"
SHOTS = Path(os.environ.get("SCREENSHOT_DIR", "screenshots"))
PASSWORD = secrets.token_urlsafe(12)
ADMIN, AGENT = "admin@demo.example", "agent@demo.example"
CUSTOMER, SECOND_CUSTOMER = "customer@demo.example", "customer2@demo.example"
OUTSIDER = "admin@second.example"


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


def register(name, email, **way_in):
    body = {"fullName": name, "email": email, "password": PASSWORD, **way_in}
    return call("POST", "/api/auth/register", body)


def seed():
    admin = register("Demo Admin", ADMIN, workspaceName="Demo Company")
    at = admin["accessToken"]
    code = call("GET", "/api/workspace", token=at)["joinCode"]

    agent = register("Support Agent", AGENT, joinCode=code)
    call("PATCH", f"/api/workspace/members/{agent['user']['id']}/role", {"role": "Agent"}, at)
    agent = call("POST", "/api/auth/login", {"email": AGENT, "password": PASSWORD})
    first = register("Customer One", CUSTOMER, joinCode=code)
    second = register("Customer Two", SECOND_CUSTOMER, joinCode=code)

    def ticket(owner, title, description, priority, category):
        body = dict(title=title, description=description, priority=priority, category=category)
        return call("POST", "/api/tickets", body, owner["accessToken"])["id"]

    def say(who, ticket_id, text, note=False):
        body = {"body": text, "isInternalNote": note}
        call("POST", f"/api/tickets/{ticket_id}/messages", body, who["accessToken"])

    def assign(ticket_id, who):
        call("PATCH", f"/api/tickets/{ticket_id}/assign", {"agentId": who["user"]["id"]}, at)

    def status(ticket_id, value):
        call("PATCH", f"/api/tickets/{ticket_id}/status", {"status": value}, at)

    export = ticket(second, "Monthly report export is empty",
                    "The CSV for November downloads with headers only.", "Medium", "Reports")
    assign(export, admin)
    say(admin, export, "Fixed the date filter. Could you try the export again?")

    login = ticket(first, "Cannot sign in on the warehouse tablet",
                   "The login button keeps spinning on the shared tablet.", "High", "Login")
    assign(login, agent)
    status(login, "InProgress")

    invoice = ticket(second, "Invoice shows the wrong delivery address",
                     "The latest invoice still has our old office address.", "Low", "Billing")
    assign(invoice, agent)
    status(invoice, "Resolved")

    ticket(first, "Barcode scanner disconnects every few minutes",
           "It drops the Bluetooth link while we are loading.", "Urgent", "Hardware")

    printer = ticket(first, "Label printer offline since this morning",
                     "Shipping labels are not printing at dock 2. We restarted it twice.",
                     "Urgent", "Hardware")
    assign(printer, agent)
    say(agent, printer, "I can see the printer is off the network. Is its blue light on?")
    say(first, printer, "The light is blinking, not solid.")
    say(agent, printer, "The dock 2 switch port was disabled during last night's update.", note=True)

    # A second workspace, to prove the first one never sees it.
    other = register("Second Admin", OUTSIDER, workspaceName="Second Company")
    ticket(other, "Private ticket of the second company", "Must stay invisible to the first.",
           "High", "Internal")
    return printer


errors = []


def new_page(browser):
    context = browser.new_context(
        viewport={"width": 1366, "height": 854}, device_scale_factor=1.5,
        timezone_id="Asia/Karachi", locale="en-GB",
    )
    page = context.new_page()
    page.on("pageerror", lambda error: errors.append(str(error)))
    return page


def sign_in(browser, email):
    page = new_page(browser)
    page.goto(f"{APP}/login")
    page.get_by_label("Email").fill(email)
    page.get_by_label("Password").fill(PASSWORD)
    page.get_by_role("button", name="Log in").click()
    expect(page.get_by_role("heading", name="Dashboard")).to_be_visible()
    return page


def shot(page, name, full=False):
    page.wait_for_timeout(600)
    page.screenshot(path=str(SHOTS / f"{name}.png"), full_page=full)
    print("saved", name)


def main():
    SHOTS.mkdir(parents=True, exist_ok=True)
    printer = seed()
    hidden = "Private ticket of the second company"

    with sync_playwright() as p:
        browser = p.chromium.launch(channel="chrome")

        admin = sign_in(browser, ADMIN)
        expect(admin.get_by_text("Live updates on")).to_be_visible()
        expect(admin.get_by_text(hidden)).to_have_count(0)
        shot(admin, "dashboard")

        admin.get_by_role("link", name="Tickets", exact=True).click()
        expect(admin.get_by_text("Barcode scanner disconnects")).to_be_visible()
        expect(admin.get_by_text(hidden)).to_have_count(0)
        shot(admin, "tickets")

        # Two people on the same ticket: messages must arrive without a reload.
        agent = sign_in(browser, AGENT)
        customer = sign_in(browser, CUSTOMER)
        for page in (agent, customer):
            page.goto(f"{APP}/tickets/{printer}")
            expect(page.get_by_text("Live updates on")).to_be_visible()

        reply_box = customer.get_by_label("Reply")
        reply_box.press_sequentially("The port light on the wall is off too.", delay=20)
        expect(agent.get_by_text("Customer One is typing")).to_be_visible()
        customer.get_by_role("button", name="Send reply").click()
        expect(agent.get_by_text("The port light on the wall is off too.")).to_be_visible()
        print("checked: typing indicator and live message")

        expect(agent.get_by_text("switch port was disabled")).to_be_visible()
        expect(customer.get_by_text("switch port was disabled")).to_have_count(0)
        print("checked: internal note hidden from the customer")

        agent.get_by_label("Reply").fill("Thanks. I have re-enabled the port. Please print a test label.")
        agent.get_by_role("button", name="Send reply").click()
        expect(customer.get_by_text("I have re-enabled the port")).to_be_visible()
        expect(customer.get_by_text("Waiting on customer").first).to_be_visible()
        print("checked: live reply and status change")
        agent.evaluate("window.scrollTo(0, 0)")
        shot(agent, "ticket-conversation")
        shot(agent, "ticket-conversation-full", full=True)

        customer.goto(APP)
        expect(customer.get_by_role("heading", name="Dashboard")).to_be_visible()
        customer.get_by_role("button", name="Ask assistant").click()
        customer.get_by_role("button", name="How do ticket statuses work?").click()
        expect(customer.get_by_text("Closest help section")).to_be_visible()
        expect(customer.get_by_text("tickets.md").first).to_be_visible()
        print("checked: assistant answers with a citation")
        customer.evaluate("document.querySelector('.assistant-messages').scrollTop = 0")
        shot(customer, "assistant")

        admin.get_by_role("link", name="Team").click()
        expect(admin.get_by_text(CUSTOMER)).to_be_visible()
        expect(admin.get_by_text(OUTSIDER)).to_have_count(0)
        print("checked: nothing from the second workspace is visible")
        shot(admin, "team")

        visitor = new_page(browser)
        visitor.goto(f"{APP}/register")
        expect(visitor.get_by_role("button", name="Join with a code")).to_be_visible()
        shot(visitor, "register")

        browser.close()

    assert not errors, errors
    print("all end-to-end checks passed")


if __name__ == "__main__":
    main()
