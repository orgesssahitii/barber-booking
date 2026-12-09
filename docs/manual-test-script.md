# Manual test script — staff dashboard and booking

Run this before every release to the shop (and once on the phone/tablet the shop will use).
The automated tests cover the rules; this script checks what only a person sees: layout, focus,
live updates between two browsers, and the whole flow end to end. About 30 minutes.

Tick each line. If something fails, write down the step number, what you saw and a screenshot.

## 0. Preparation

| | |
| --- | --- |
| Database | Development database with the placeholder seed (`dotnet ef database update`). Never production. |
| Owner login | `DevelopmentAccounts:OwnerEmail` / `:OwnerPassword` in user secrets (linked to Arben at startup). |
| Start | Backend: launch profile **https** (logins need HTTPS). Frontend: `npm run dev` in `frontend/`, or the profile **https (built frontend)** after `npm run build`. |
| Browsers | **A** = normal window (owner). **B** = private window (staff/customer). Both at https://localhost:7066. |
| Phone check | DevTools device mode 375 × 812, or a real phone on the same network. |

Today below means the shop's today (Prishtina time). Pick a working day with free time for "a free time".

## 1. Login and logout

1. [ ] A: open `/admin` → redirected to `/sq/hyrje?returnUrl=%2Fadmin`.
2. [ ] Wrong password → "wrong email or password" (same text for an unknown email). No hint which part was wrong.
3. [ ] Correct owner login → back on `/admin`, today's day view, badge **Live**.
4. [ ] Open `/admin/week/<a date>?staff=all` while logged out (in B) → after login you land on exactly that URL.
5. [ ] User menu → **Dil / Log out** → confirmation page → logged out; `/admin` asks for a login again.
6. [ ] Five wrong passwords in a row → the sixth (even correct) is refused for 15 minutes (lockout). *(Use a test account, not the owner.)*

## 2. Calendar (owner, browser A)

7. [ ] Day view: one column per staff member, grey outside their shifts, Arben's lunch break grey, opening hours as the frame.
8. [ ] **T** = today, **←/→** = previous/next day, **D/W** = day/week. Date picker jumps to a date.
9. [ ] Department filter Men/Women hides the other department's columns; Staff filter "only one person" shows one column.
10. [ ] Week view: one column per day, overlapping bookings side by side, clicking a day header opens that day.
11. [ ] Browser **Back** closes an open panel instead of leaving the page.

## 3. Quick add (the 10-second booking)

12. [ ] Click an empty time in Arben's column → drawer "Rezervim i ri", staff + time already filled in, cursor in the phone field.
13. [ ] Type a phone of an **existing** customer → suggestion appears; full number → picked automatically (name, last visit, no-shows shown).
14. [ ] New customer: phone `044 555 666` + name → **Enter** books → toast "U rezervua: …", booking visible in the column.
15. [ ] Invalid phone `12` → message under the field, focus on the field, nothing sent.
16. [ ] A time outside Arben's shift → warning list + **Rezervo gjithsesi** → books after confirming.
17. [ ] A time overlapping an existing booking → "not free" + chips with free times; no "book anyway". Click a chip → time changes → book.
18. [ ] Source (Phone/Instagram/Walk-in) is remembered for the next booking.

## 4. Appointment panel

19. [ ] Click a booking → details: customer, phone (tap to call on the phone), time, service, price, source, status.
20. [ ] Before its start time: **Kryer / Nuk erdhi** disabled, hint shown.
21. [ ] After its start: **Kryer** → status Completed, notice shown; **Ktheje në rezervuar** undoes it.
22. [ ] **Nuk erdhi** → customer's no-show count goes up (visible next time in quick add).
23. [ ] **Anulo terminin** → confirmation with "Jo, mbaje" focused; **Po, anuloje** → cancelled, slot free again.
24. [ ] **Move**: other time + other staff → saved, notice "U zhvendos: …". To a taken time → chips with that person's free times.
25. [ ] Concurrency: open the same booking in A and B, change it in B, then in A → "Dikush tjetër e ndryshoi…", A shows the new state.

## 5. Live updates (A = owner, B = staff or the public site)

26. [ ] B: book online on `/sq/rezervo` → A shows a toast "Rezervim i ri online …" within a few seconds; **Hap** opens it.
27. [ ] B: cancel the online booking with its manage link → A's calendar updates without reload.
28. [ ] Stop the backend for 30 s → A shows **Duke u rilidhur…** / offline; start it → back to **Live**, calendar reloaded.

## 6. Owner settings (`/admin/settings`)

29. [ ] User menu → **Cilësimet** → three tabs: Services, Staff, Hours & rules. Back/forward switch tabs and close drawers.
30. [ ] Service: duration `7`, price `8,555` → messages under both fields, focus on duration, nothing saved.
31. [ ] Service: price `9,50` → saved, toast, price list on the public site `/sq/sherbimet` shows 9,50 €.
32. [ ] Service that has bookings → **Delete** refused with "hide it instead"; untick Active + On website → gone from the website, old bookings keep it.
33. [ ] New service in Women → only Women staff can be ticked.
34. [ ] Staff: shift end before start → message; split shift (12–15, 16–20) → saved, the calendar shows the gap.
35. [ ] Staff: your own role and "active" cannot be changed (hint shown).
36. [ ] Staff with future bookings → deactivate refused with the number of bookings.
37. [ ] Hours: Saturday closing before opening → message; 09–17 → saved; online booking for Saturday offers nothing after 17:00.
38. [ ] Slot interval 30 → the booking page offers half-hour times only.

## 7. Invitation link

39. [ ] Staff → Driton → email + language → **Krijo lidhjen** → link shown once, focused, **Kopjo** copies it.
40. [ ] B: open the link → "Set your password" with name and email. Different passwords → message. Short password → message.
41. [ ] Good password → logged in as Driton in B, dashboard in the link's language, only Driton's column by default.
42. [ ] Open the same link again → "invalid link" page (404). A new link for Driton makes the previous one invalid.
43. [ ] The link's token does not appear in `logs/barberbooking-*.log` (search for `token=`).

## 8. Roles (B logged in as Driton = Staff)

44. [ ] No **Cilësimet** in the user menu; `/admin/settings` shows "only the owner"; `/api/staff/settings` answers 403.
45. [ ] Arben's booking opens read-only ("vetëm Arben, recepsioni ose pronari…"), no action buttons.
46. [ ] Driton can quick-add in his own column and mark his own bookings done.
47. [ ] A: change Driton's role to Reception → within 5 minutes B must log in again and then sees all bookings.
48. [ ] A: deactivate a staff member without future bookings → their session ends within 5 minutes, login refused.

## 9. Public site and booking (customer, browser B logged out)

49. [ ] `/sq` and `/en`: home, services, gallery, contact; language switch keeps the page.
50. [ ] Book a free time end to end; confirmation shows service, staff, time, price; **Add to calendar** downloads an .ics.
51. [ ] The manage link: change time, then cancel; after the cutoff (2 h before) only "call us" is offered.
52. [ ] Booking form with an invalid phone → message under the field; two clicks on Confirm book only once.

## 10. Phone width (375 px) and keyboard

53. [ ] Dashboard: toolbar wraps, columns scroll sideways, drawers fill the screen, Save buttons reachable.
54. [ ] Settings drawers: all fields reachable, the invite link box fully visible.
55. [ ] Whole quick add with keyboard only (Tab, arrows in suggestions, Enter, Escape closes the list, then the drawer).
56. [ ] English: switch the dashboard language → all texts English, choice remembered after logout/login.

Result: date ______ tester ______ build/commit ______ passed ___ / 56
