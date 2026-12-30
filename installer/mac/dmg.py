# The window of the disk image, for dmgbuild.
app = defines["app"]
files = [app]
symlinks = {"Applications": "/Applications"}
format = "ULFO"
background = "installer/mac/background.png"
window_rect = ((300, 300), (600, 400))
icon_locations = {"TaskbarStats.app": (160, 185), "Applications": (440, 185)}
icon_size = 96
text_size = 13
show_toolbar = show_sidebar = show_status_bar = show_pathbar = show_tab_view = False
