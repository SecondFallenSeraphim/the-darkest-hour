# Staff intel (CMU/RMC-style): folders, disks, password terminals, homeworld relay.

dh-intel-color-red = red
dh-intel-color-black = black
dh-intel-color-blue = blue
dh-intel-color-yellow = yellow
dh-intel-color-white = white

dh-intel-reading-start = You start reading the {$thing}.
dh-intel-reading-finished = You finish reading the {$thing}.
dh-intel-reading-no-code = You don't notice anything useful beyond the text itself.
dh-intel-clue-found = You make out something about {$clue}.
dh-intel-clue-generic = code [bold]{$code}[/bold]
dh-intel-clue-disk = disk decryption key [bold]{$code}[/bold]
dh-intel-clue-terminal = data terminal password [bold]{$code}[/bold]
dh-intel-clue-research = research reference [bold]{$code}[/bold]

dh-intel-examine-code = Noted code: [bold]{$code}[/bold].
dh-intel-examine-submitted = This intelligence has already been filed.
dh-intel-examine-ready = Ready to deposit at an intel computer or homeworld relay.
dh-intel-examine-locked = Needs processing before it can be filed.

dh-intel-submit-start = You start filing the intelligence...
dh-intel-submit-done = Intelligence filed. Command points +{$points}.
dh-intel-submit-already = This has already been filed.
dh-intel-submit-not-ready = Process this first (read the document or decrypt the disk).
dh-intel-submit-no-faction = Only assault-force personnel can file intelligence here.
dh-intel-submit-wrong-faction = This uplink does not accept your side's intelligence.

dh-intel-disk-reader-key-prompt = Enter the encryption key
dh-intel-disk-reader-occupied = There's already a disk in the SIGINT terminal.
dh-intel-disk-reader-empty = The SIGINT terminal has no disk inserted.
dh-intel-disk-reader-insert-failed = The disk cannot be inserted.
dh-intel-disk-reader-wrong-key = The reader buzzes and ejects the disk.
dh-intel-disk-reader-already = This disk has already been decrypted.
dh-intel-disk-reader-finished = The SIGINT terminal finishes the decrypt and ejects the disk.
dh-intel-disk-reader-terminal-clue = Decrypted data mentions terminal password [bold]{$code}[/bold].

dh-intel-data-terminal-password-prompt = Enter the password
dh-intel-data-terminal-wrong-password = The terminal rejects the password.
dh-intel-data-terminal-started = You start uploading the data.
dh-intel-data-terminal-finished = The terminal finishes the upload. Command points +{$points}.
dh-intel-data-terminal-complete = The data upload already finished successfully.

dh-intel-password-ui-title = Access code
dh-intel-password-ui-placeholder = Code
dh-intel-password-ui-enter = Enter

dh-intel-homeworld-deployed = {CAPITALIZE($user)} sets up the portable homeworld relay.
dh-intel-homeworld-fold-verb = Fold relay

dh-intel-scanner-start = You start scanning the {$thing}.
dh-intel-scanner-finished = Scan complete: {$thing} filed into your intel catalog.
dh-intel-scanner-already = This document is already processed.

dh-intel-review-ui-title = Intelligence catalog
dh-intel-review-ui-refresh = Refresh
dh-intel-review-ui-count = Entries: {$count}
dh-intel-review-ui-empty-tab = Nothing here yet.
dh-intel-review-tab-documents = Documents
dh-intel-review-tab-disks = Disk keys
dh-intel-review-tab-passwords = Terminal passwords
dh-intel-review-tab-research = Research
dh-intel-review-row = [bold]{$title}[/bold] — code [color=#7fc4e8]{$code}[/color]
dh-intel-review-row-no-code = [bold]{$title}[/bold] — no usable code
