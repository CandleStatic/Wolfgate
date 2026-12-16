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

## The lobby's test merge panel and the description window.

wg-title-screen-test-merges = Test Merges
wg-title-screen-test-merge-title = #{ $number } { $title }
wg-title-screen-test-merge-author = by { $author }
wg-title-screen-test-merge-description = Description
wg-title-screen-test-merge-description-tooltip = Read pull request #{ $number }'s description.
wg-title-screen-test-merge-open = Open on GitHub
wg-title-screen-test-merge-no-description = This build doesn't include the pull request's description.
wg-title-screen-test-merge-no-test-notes = The description has no testing notes.
