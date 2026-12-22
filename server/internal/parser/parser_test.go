package parser

import (
	"os"
	"slices"
	"strings"
	"testing"

	"github.com/relya/sked/server/internal/pdfx"
	"github.com/relya/sked/server/internal/schedule"
)

func parseFile(t *testing.T, name string) Result {
	t.Helper()
	f, err := os.Open("../../testdata/" + name)
	if err != nil {
		t.Fatal(err)
	}
	defer f.Close()
	st, err := f.Stat()
	if err != nil {
		t.Fatal(err)
	}
	pages, err := pdfx.Read(f, st.Size())
	if err != nil {
		t.Fatal(err)
	}
	return Parse(pages)
}

func groupDay(t *testing.T, res Result, date, group string) schedule.GroupDay {
	t.Helper()
	for _, d := range res.Days {
		if d.Date != date {
			continue
		}
		for _, g := range d.Groups {
			if g.Group == group {
				return g
			}
		}
	}
	t.Fatalf("%s %s not found", date, group)
	return schedule.GroupDay{}
}

func lesson(t *testing.T, g schedule.GroupDay, pair int, sub schedule.Subgroup) schedule.Lesson {
	t.Helper()
	for _, l := range g.Lessons {
		if l.Pair == pair && l.Subgroup == sub {
			return l
		}
	}
	t.Fatalf("%s: no lesson for pair %d subgroup %d in %+v", g.Group, pair, sub, g.Lessons)
	return schedule.Lesson{}
}

func TestParseSPO(t *testing.T) {
	res := parseFile(t, "spo.pdf")
	if res.Building != 1 {
		t.Errorf("building = %d, want 1 (from page header)", res.Building)
	}
	var dates []string
	for _, d := range res.Days {
		dates = append(dates, d.Date)
	}
	if got, want := len(dates), 3; got != want || dates[0] != "2026-10-23" || dates[2] != "2026-10-26" {
		t.Fatalf("dates = %v", dates)
	}

	do := groupDay(t, res, "2026-10-23", "ДО-324")
	want := schedule.Lesson{Pair: 1, Building: 1, Start: "08:30", End: "10:00", Subject: "ВРпПСМ", Teacher: "Манькова Е.А.", Room: "23/1", Subgroup: 1}
	if got := lesson(t, do, 1, 1); got != want {
		t.Errorf("ДО-324 pair 1 = %+v, want %+v", got, want)
	}
	if got := lesson(t, do, 2, 2); got.Subject != "Кадровое делопроизводство" || got.Room != "24/1" || got.Teacher != "Киселева Т.В." {
		t.Errorf("wrapped subject in subgroup 2: %+v", got)
	}

	// Pair 3 of ИСП-225а is a merged cell: a whole-group lesson.
	isp := groupDay(t, res, "2026-10-23", "ИСП-225а")
	if got := lesson(t, isp, 3, 0); got.Subject != "ПОПД" || got.Room != "24/1" {
		t.Errorf("merged cell: %+v", got)
	}
	// Pair 1 only has subgroup 1; overflowing text must not leak into subgroup 2.
	for _, l := range isp.Lessons {
		if l.Pair == 1 && l.Subgroup != 1 {
			t.Errorf("unexpected pair 1 lesson %+v", l)
		}
	}
}

func TestParseRemoteAndNotes(t *testing.T) {
	res := parseFile(t, "spo.pdf")

	sat := groupDay(t, res, "2026-10-24", "ЭСС-225")
	l := lesson(t, sat, 1, 0)
	if !l.IsRemote || l.Room != "" || l.Teacher != "Коваленко В.С." || l.Subject != "ДСиКТС" {
		t.Errorf("remote lesson: %+v", l)
	}
	// The Saturday page has no bell times; derived ones must be marked.
	if l.TimeSource == "" {
		t.Errorf("derived time %q-%q not marked", l.Start, l.End)
	}

	sis := groupDay(t, res, "2026-10-24", "СИС-126")
	if got := sis.StartsAt(0); got != "11:10" {
		t.Errorf("startsAt = %q, want 11:10", got)
	}

	do := groupDay(t, res, "2026-10-23", "ДО-324")
	var lunch *schedule.Note
	for i, n := range do.Notes {
		if n.Kind == schedule.NoteLunch {
			lunch = &do.Notes[i]
		}
	}
	if lunch == nil || lunch.Time != "10:55" || lunch.EndTime != "11:20" || lunch.Subgroup != 1 {
		t.Errorf("split lunch note not joined: %+v", do.Notes)
	}
}

// The exam cell says "с 8:30" ("from 8:30") after the teacher; it equals the
// start of pair 1, so it must not be repeated as a note.
func TestParseMergedAcrossPairs(t *testing.T) {
	res := parseFile(t, "spo.pdf")
	g := groupDay(t, res, "2026-10-26", "ЭСС-225")
	if len(g.Lessons) != 1 {
		t.Fatalf("lessons = %+v, want one merged exam", g.Lessons)
	}
	l := g.Lessons[0]
	if l.Subject != `Экзамен "Электротехника"` || l.Teacher != "Андрианов Н.В." || l.Room != "114/1" ||
		l.Pair != 1 || l.PairTo != 6 || l.Start != "08:30" || l.End != "18:50" || l.Note != "" {
		t.Errorf("exam = %+v", l)
	}
}

func TestParseNPO(t *testing.T) {
	res := parseFile(t, "npo.pdf")
	if res.Building != 2 {
		t.Errorf("building = %d, want 2", res.Building)
	}
	g := groupDay(t, res, "2026-10-23", "РУПО-126б")
	if got := lesson(t, g, 2, 1); got.Subject != "Информатика" || got.Start != "10:40" || got.End != "12:40" {
		t.Errorf("npo subgroup lesson: %+v", got)
	}
	if got := lesson(t, g, 2, 2); got.Subject != "Физика" || got.Room != "3/2" {
		t.Errorf("npo subgroup 2: %+v", got)
	}
	ru := groupDay(t, res, "2026-10-23", "РУПО-126ис")
	if got := lesson(t, ru, 4, 0); got.Room != "11 цех" {
		t.Errorf("workshop room: %+v", got)
	}
}

func TestNoUnrecognisedCells(t *testing.T) {
	for _, name := range []string{"npo.pdf", "spo.pdf", "npo-2026-10-26.pdf", "spo-2026-10-26.pdf", "spo-2026-12-21.pdf", "npo-2026-12-21.pdf"} {
		res := parseFile(t, name)
		for _, w := range res.Warnings {
			// Missing bell times on remote Saturdays are expected.
			if !strings.Contains(w, "no bell times") {
				t.Errorf("%s: %s", name, w)
			}
		}
	}
}

func TestMissingTimesAreDerived(t *testing.T) {
	// Saturday 24.10 has no bell times. Pairs last an hour on Saturdays, with
	// the weekday first start and breaks.
	spo := parseFile(t, "spo.pdf")
	sat := groupDay(t, spo, "2026-10-24", "ЭСС-225")
	for pair, want := range map[int][2]string{1: {"08:30", "09:30"}, 2: {"09:40", "10:40"}, 3: {"11:10", "12:10"}, 4: {"12:20", "13:20"}} {
		l := lesson(t, sat, pair, 0)
		if l.Start != want[0] || l.End != want[1] || l.TimeSource != schedule.TimeFromBells {
			t.Errorf("spo saturday pair %d = %s–%s (%s), want %s–%s", pair, l.Start, l.End, l.TimeSource, want[0], want[1])
		}
	}

	// In-person PE after remote pairs, with "Занятия начинаются с 11:50"
	// ("classes start at 11:50"): the Saturday grid (pair 3 = 11:20) is
	// shifted to start at 11:50.
	npo := parseFile(t, "npo.pdf")
	g := groupDay(t, npo, "2026-10-24", "ИСП-225ис")
	if l := lesson(t, g, 1, 0); l.Start != "09:00" || l.End != "10:00" || l.TimeSource != schedule.TimeFromBells {
		t.Errorf("remote pair 1 = %+v", l)
	}
	if l := lesson(t, g, 3, 0); l.Start != "11:50" || l.End != "12:50" || l.TimeSource != schedule.TimeFromStartsAt {
		t.Errorf("in-person pair 3 = %+v", l)
	}
	if l := lesson(t, g, 4, 0); l.Start != "13:00" || l.End != "14:00" || l.TimeSource != schedule.TimeFromStartsAt {
		t.Errorf("in-person pair 4 = %+v", l)
	}

	// Times present in the PDF are never marked.
	if l := lesson(t, groupDay(t, spo, "2026-10-23", "ДО-324"), 1, 1); l.TimeSource != "" {
		t.Errorf("pdf time marked as derived: %+v", l)
	}
}

// Thursday 29.10 in building 2 is a shortened day: pairs 1–4 print 60-minute
// times and the remote pairs 5–6 print none. They continue the day's own
// grid, a lunch is printed under each block, and a room may be a bare number.
func TestShortenedDay(t *testing.T) {
	npo := parseFile(t, "npo-2026-10-26.pdf")
	ru := groupDay(t, npo, "2026-10-29", "РУПО-126р")
	for pair, want := range map[int][2]string{5: {"14:10", "15:10"}, 6: {"15:20", "16:20"}} {
		if l := lesson(t, ru, pair, 0); l.Start != want[0] || l.End != want[1] || l.TimeSource != schedule.TimeFromBells {
			t.Errorf("pair %d = %s–%s (%s), want %s–%s", pair, l.Start, l.End, l.TimeSource, want[0], want[1])
		}
	}

	for _, group := range []string{"РУПО-126б", "СИС-126", "МТО-126"} {
		var lunch []string
		for _, n := range groupDay(t, npo, "2026-10-29", group).Notes {
			if n.Kind == schedule.NoteLunch {
				lunch = append(lunch, n.Time+"-"+n.EndTime)
			}
		}
		if len(lunch) != 1 || lunch[0] != "11:10-11:50" {
			t.Errorf("%s lunch = %v, want the block's 11:10-11:50", group, lunch)
		}
	}

	if l := lesson(t, groupDay(t, npo, "2026-10-29", "СИС-126"), 2, 0); l.Subject != "Обществознание" || l.Room != "10" {
		t.Errorf("bare room: %+v", l)
	}

	// Building 1 keeps its usual 90-minute pairs, so missing pairs keep the
	// usual times even though pair 4 ends early that day.
	spo := parseFile(t, "spo-2026-10-26.pdf")
	if l := lesson(t, groupDay(t, spo, "2026-10-29", "ДО-324"), 5, 0); l.Start != "15:40" || l.End != "17:10" {
		t.Errorf("spo pair 5 = %s–%s, want 15:40–17:10", l.Start, l.End)
	}
}

func TestPairColumnExcludesTwoDigitLessonNumbers(t *testing.T) {
	res := parseFile(t, "spo-2026-12-21.pdf")
	g := groupDay(t, res, "2026-12-23", "СИС-126")
	want := []schedule.Lesson{
		{Pair: 4, Building: 1, Start: "13:50", End: "15:20", Subject: "История", Teacher: "Шарова О.С.", Room: "16/1"},
		{Pair: 5, Building: 1, Start: "15:40", End: "17:10", Subject: "Инд. проект", Teacher: "Семчук М.Н.", Room: "118/1"},
		{Pair: 6, Building: 1, Start: "17:20", End: "18:50", Subject: "Инд. проект", Teacher: "Семчук М.Н.", Room: "118/1"},
	}
	if !slices.Equal(g.Lessons, want) {
		t.Errorf("СИС-126 lessons = %+v, want %+v", g.Lessons, want)
	}

	// A duplicate row also used to split this merged exam cell.
	exam := groupDay(t, res, "2026-12-24", "ИКС-324")
	if len(exam.Lessons) != 1 || exam.Lessons[0].Pair != 1 || exam.Lessons[0].PairTo != 6 || exam.Lessons[0].Room != "113/1" {
		t.Errorf("ИКС-324 exam = %+v", exam.Lessons)
	}
}

func TestDecemberSchedule(t *testing.T) {
	spo := parseFile(t, "spo-2026-12-21.pdf")
	npo := parseFile(t, "npo-2026-12-21.pdf")
	// The same 44 groups move between buildings each day. The first
	// column of each block is less than 30 points from the header label.
	for i, date := range []string{"2026-12-21", "2026-12-22", "2026-12-23", "2026-12-24"} {
		seen := map[string]bool{}
		for _, res := range []Result{spo, npo} {
			if len(res.Days) != 4 || res.Days[i].Date != date {
				t.Fatalf("building %d: missing date %s", res.Building, date)
			}
			for _, g := range res.Days[i].Groups {
				if seen[g.Group] || len(g.Lessons) == 0 {
					t.Errorf("%s %s: duplicate or empty group", date, g.Group)
				}
				seen[g.Group] = true
				var occupied [7][3]bool
				for _, l := range g.Lessons {
					last := l.PairTo
					if last == 0 {
						last = l.Pair
					}
					if l.Pair < 1 || last < l.Pair || last > 6 || l.Start == "" || l.Start >= l.End {
						t.Fatalf("%s %s: invalid lesson %+v", date, g.Group, l)
					}
					for p := l.Pair; p <= last; p++ {
						for _, sub := range []schedule.Subgroup{1, 2} {
							if l.Subgroup != 0 && l.Subgroup != sub {
								continue
							}
							if occupied[p][sub] {
								t.Errorf("%s %s: overlap at pair %d subgroup %d", date, g.Group, p, sub)
							}
							occupied[p][sub] = true
						}
					}
					if strings.HasPrefix(l.Subject, "Экзамен") && (l.Teacher == "" || l.Room == "" || strings.Contains(l.Subject, "ауд.")) {
						t.Errorf("%s %s: incomplete exam %+v", date, g.Group, l)
					}
				}
			}
		}
		if len(seen) != 44 {
			t.Errorf("%s: got %d groups, want 44", date, len(seen))
		}
	}

	exam := lesson(t, groupDay(t, spo, "2026-12-23", "ИКС-423"), 1, 0)
	if exam.Teacher != "Коваленко В.С., Соколов Д.В." || exam.Room != "111/1" || exam.Note != "с 15:40" ||
		exam.Subject != `Экзамен ПМ.02 "Техническая эксплуатация инфокоммуникационных систем"` {
		t.Errorf("wrapped exam = %+v", exam)
	}
}
