## The window title: the server's name, then the shift details.

wg-title-screen-window = { $name } — { $details }
wg-title-screen-separator = {" · "}
wg-title-screen-shift = Shift #{ $round }
wg-title-screen-lobby = Lobby
wg-title-screen-duration = { $hours ->
    [0] { $minutes }m
   *[other] { $hours }h { $minutes }m
}
wg-title-screen-players = { $count } { $count ->
    [one] Player
   *[other] Players
}
wg-title-screen-defcon = DEFCON { $level }

## The lobby's test merge panel.

wg-title-screen-test-merges = Test Merges
wg-title-screen-test-merge-title = #{ $number } { $title }
wg-title-screen-test-merge-author = by { $author }
wg-title-screen-test-merge-open = View PR
wg-title-screen-test-merge-open-tooltip = Open pull request #{ $number } on GitHub.
