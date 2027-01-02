//! Stemline Setup — GUI + silent CLI entry point.
//! © 2027-2028 QuityRolled

use std::path::{Path, PathBuf};
use std::sync::mpsc::{self, Receiver};
use std::time::Duration;

use eframe::egui::{self, Color32, Pos2, Rect, RichText, Stroke, Vec2};
use stemline_setup::*;

const LOGO_PNG: &[u8] = include_bytes!("../../src/Stemline.App/Assets/se-256.png");
const BANNER_PNG: &[u8] = include_bytes!("../../src/Stemline.App/Assets/stemline-banner.png");
const FONT_REGULAR: &[u8] = include_bytes!("../../src/Stemline.App/Assets/Fonts/Manrope-Regular.ttf");
const FONT_SEMIBOLD: &[u8] = include_bytes!("../../src/Stemline.App/Assets/Fonts/Manrope-SemiBold.ttf");
const FONT_BOLD: &[u8] = include_bytes!("../../src/Stemline.App/Assets/Fonts/Manrope-Bold.ttf");

const BG: Color32 = Color32::from_rgb(0x0B, 0x12, 0x20);
const CARD: Color32 = Color32::from_rgb(0x10, 0x18, 0x2A);
const FIELD: Color32 = Color32::from_rgb(0x0C, 0x14, 0x24);
const BORDER: Color32 = Color32::from_rgb(0x1E, 0x2B, 0x44);
const TEXT: Color32 = Color32::from_rgb(0xF2, 0xF5, 0xFF);
const MUTED: Color32 = Color32::from_rgb(0x8F, 0x9C, 0xBD);
const BLUE: Color32 = Color32::from_rgb(ACCENT_BLUE[0], ACCENT_BLUE[1], ACCENT_BLUE[2]);
const GREEN: Color32 = Color32::from_rgb(ACCENT_GREEN[0], ACCENT_GREEN[1], ACCENT_GREEN[2]);
const DANGER: Color32 = Color32::from_rgb(0xFF, 0xB4, 0xBA);
const DANGER_BG: Color32 = Color32::from_rgb(0x3A, 0x1F, 0x2A);

fn main() {
    let parsed = parse_args(std::env::args_os().skip(1));
    let platform = PlatformKind::current();
    let lang = parsed.lang.unwrap_or_else(Lang::detect);
    let dir = match parsed.dir.clone().or_else(|| platform.default_dir().ok()) {
        Some(dir) => dir,
        None => {
            eprintln!("{}", t(lang, "error.folder"));
            std::process::exit(1);
        }
    };

    if parsed.uninstall {
        match uninstall(&dir, platform, parsed.purge) {
            Ok(()) => {
                if !parsed.silent {
                    println!("{}", t(lang, "uninstall.done"));
                }
                std::process::exit(0);
            }
            Err(err) => {
                eprintln!("{err}");
                std::process::exit(1);
            }
        }
    }

    if parsed.silent {
        let opts = InstallOptions {
            dir: dir.clone(),
            shortcuts: !parsed.no_shortcuts,
            launch: !parsed.no_launch,
            lang,
        };
        match run_install(&opts, platform, &mut |_, _| {}) {
            Ok(()) => std::process::exit(0),
            Err(err) => {
                eprintln!("{err}");
                std::process::exit(1);
            }
        }
    }

    let options = eframe::NativeOptions {
        viewport: egui::ViewportBuilder::default()
            .with_inner_size([700.0, 660.0])
            .with_min_inner_size([700.0, 660.0])
            .with_max_inner_size([700.0, 660.0])
            .with_resizable(false)
            .with_decorations(false)
            .with_transparent(false)
            .with_title(t(lang, "window.title"))
            .with_icon(load_icon()),
        ..Default::default()
    };
    let app = SetupApp::new(lang, dir, platform);
    if let Err(err) = eframe::run_native(
        t(lang, "window.title"),
        options,
        Box::new(move |cc| {
            install_fonts(&cc.egui_ctx);
            Ok(Box::new(app))
        }),
    ) {
        eprintln!("{err}");
        std::process::exit(1);
    }
}

fn run_install(
    opts: &InstallOptions,
    platform: PlatformKind,
    progress: &mut dyn FnMut(u32, &str),
) -> Result<(), String> {
    if platform == PlatformKind::Windows {
        let exe = std::env::current_exe().map_err(|e| e.to_string())?;
        let bytes = std::fs::read(exe).map_err(|e| e.to_string())?;
        let payload = payload_from_bytes(&bytes).map_err(|_| t(opts.lang, "error.payload").to_string())?;
        install_from_payload(&payload, opts, platform, progress)?;
    } else {
        let exe = std::env::current_exe().map_err(|e| e.to_string())?;
        let source = exe.parent().ok_or_else(|| t(opts.lang, "error.payload").to_string())?;
        install_linux_from(source, opts, progress)?;
    }
    if opts.launch {
        launch_app(&opts.dir, platform).map_err(|e| format!("{}{e}", t(opts.lang, "error.launch")))?;
    }
    Ok(())
}

fn load_icon() -> egui::IconData {
    match image::load_from_memory(LOGO_PNG) {
        Ok(img) => {
            let rgba = img.to_rgba8();
            egui::IconData {
                rgba: rgba.as_raw().clone(),
                width: rgba.width(),
                height: rgba.height(),
            }
        }
        Err(_) => egui::IconData::default(),
    }
}

fn install_fonts(ctx: &egui::Context) {
    let mut fonts = egui::FontDefinitions::default();
    if let Some(family) = fonts.families.get_mut(&egui::FontFamily::Proportional) {
        for (name, data) in [
            ("manrope-regular", FONT_REGULAR),
            ("manrope-semibold", FONT_SEMIBOLD),
            ("manrope-bold", FONT_BOLD),
        ] {
            fonts.font_data.insert(
                name.to_owned(),
                std::sync::Arc::new(egui::FontData::from_static(data)),
            );
        }
        for name in ["manrope-regular", "manrope-semibold", "manrope-bold"] {
            family.insert(0, name.to_owned());
        }
    }
    ctx.set_fonts(fonts);
}

fn texture_from_png(ctx: &egui::Context, name: &str, bytes: &[u8]) -> Option<egui::TextureHandle> {
    let img = image::load_from_memory(bytes).ok()?.to_rgba8();
    let color = egui::ColorImage::from_rgba_unmultiplied(
        [img.width() as usize, img.height() as usize],
        img.as_raw(),
    );
    Some(ctx.load_texture(name, color, egui::TextureOptions::LINEAR))
}

fn gradient_rect(painter: &egui::Painter, rect: Rect, left: Color32, right: Color32) {
    let mut mesh = egui::Mesh::default();
    mesh.colored_vertex(rect.left_top(), left);
    mesh.colored_vertex(rect.right_top(), right);
    mesh.colored_vertex(rect.right_bottom(), right);
    mesh.colored_vertex(rect.left_bottom(), left);
    mesh.add_triangle(0, 1, 2);
    mesh.add_triangle(0, 2, 3);
    painter.add(egui::Shape::mesh(mesh));
}

fn blend(a: Color32, b: Color32, t: f32) -> Color32 {
    let mix = |x: u8, y: u8| (x as f32 + (y as f32 - x as f32) * t) as u8;
    Color32::from_rgb(mix(a.r(), b.r()), mix(a.g(), b.g()), mix(a.b(), b.b()))
}

fn gradient_button(ui: &mut egui::Ui, text: &str, min_width: f32) -> egui::Response {
    let size = Vec2::new(min_width, 44.0);
    let (rect, response) = ui.allocate_exact_size(size, egui::Sense::click());
    if ui.is_rect_visible(rect) {
        let hover = ui.rect_contains_pointer(rect);
        let painter = ui.painter();
        let mid = blend(BLUE, GREEN, 0.5);
        painter.rect_filled(rect, 12.0, if hover { blend(mid, Color32::WHITE, 0.12) } else { mid });
        let inner = rect.shrink2(Vec2::new(3.0, 5.0));
        gradient_rect(&painter.with_clip_rect(inner), inner, BLUE, GREEN);
        painter.text(
            rect.center(),
            egui::Align2::CENTER_CENTER,
            text,
            egui::FontId::proportional(14.0),
            Color32::from_rgb(0x08, 0x16, 0x22),
        );
    }
    response
}

fn ghost_button(ui: &mut egui::Ui, text: &str, min_width: f32) -> egui::Response {
    let size = Vec2::new(min_width, 44.0);
    let (rect, response) = ui.allocate_exact_size(size, egui::Sense::click());
    if ui.is_rect_visible(rect) {
        let hover = ui.rect_contains_pointer(rect);
        let painter = ui.painter();
        painter.rect_filled(rect, 12.0, if hover { Color32::from_rgb(0x1A, 0x25, 0x3C) } else { Color32::from_rgb(0x14, 0x1D, 0x31) });
        painter.rect_stroke(rect, 12.0, Stroke::new(1.0, BORDER), egui::StrokeKind::Inside);
        painter.text(
            rect.center(),
            egui::Align2::CENTER_CENTER,
            text,
            egui::FontId::proportional(13.5),
            TEXT,
        );
    }
    response
}

fn checkbox_row(ui: &mut egui::Ui, checked: &mut bool, label: &str, hint: &str) {
    let frame = egui::Frame::new()
        .fill(Color32::from_rgb(0x0E, 0x16, 0x27))
        .stroke(Stroke::new(1.0, BORDER))
        .corner_radius(14)
        .inner_margin(egui::Margin::symmetric(14, 10));
    frame.show(ui, |ui| {
        ui.set_width(ui.available_width());
        ui.horizontal(|ui| {
            let box_size = Vec2::new(18.0, 18.0);
            let (rect, response) = ui.allocate_exact_size(box_size, egui::Sense::click());
            if response.clicked() {
                *checked = !*checked;
            }
            let fill = if *checked { blend(BLUE, GREEN, 0.5) } else { Color32::from_rgb(0x0C, 0x14, 0x24) };
            ui.painter().rect_filled(rect, 5.0, fill);
            ui.painter().rect_stroke(rect, 5.0, Stroke::new(1.0, if *checked { fill } else { BORDER }), egui::StrokeKind::Inside);
            if *checked {
                let c = rect.center();
                ui.painter().line_segment([Pos2::new(c.x - 4.0, c.y), Pos2::new(c.x - 1.0, c.y + 3.0)], Stroke::new(2.0, Color32::from_rgb(0x08, 0x16, 0x22)));
                ui.painter().line_segment([Pos2::new(c.x - 1.0, c.y + 3.0), Pos2::new(c.x + 4.5, c.y - 3.0)], Stroke::new(2.0, Color32::from_rgb(0x08, 0x16, 0x22)));
            }
            ui.add_space(8.0);
            ui.vertical(|ui| {
                let label_resp = ui.label(RichText::new(label).size(13.5).color(TEXT).strong());
                ui.label(RichText::new(hint).size(11.0).color(MUTED));
                if label_resp.interact(egui::Sense::click()).clicked() {
                    *checked = !*checked;
                }
            });
        });
    });
}

enum Page {
    Setup,
    Installing { progress: u32, file: String },
    Done { launched: bool },
    Error(String),
}

enum WorkerMsg {
    Progress(u32, String),
    Finished(Result<bool, String>),
}

struct SetupApp {
    lang: Lang,
    dir_text: String,
    shortcuts: bool,
    launch: bool,
    page: Page,
    platform: PlatformKind,
    logo: Option<egui::TextureHandle>,
    banner: Option<egui::TextureHandle>,
    receiver: Option<Receiver<WorkerMsg>>,
    textures_loaded: bool,
}

impl SetupApp {
    fn new(lang: Lang, dir: PathBuf, platform: PlatformKind) -> Self {
        Self {
            lang,
            dir_text: dir.display().to_string(),
            shortcuts: true,
            launch: true,
            page: Page::Setup,
            platform,
            logo: None,
            banner: None,
            receiver: None,
            textures_loaded: false,
        }
    }

    fn start_install(&mut self, ctx: &egui::Context) {
        let dir = PathBuf::from(self.dir_text.trim());
        if dir.as_os_str().is_empty() {
            self.page = Page::Error(t(self.lang, "error.folder").to_string());
            return;
        }
        let opts = InstallOptions {
            dir,
            shortcuts: self.shortcuts,
            launch: self.launch,
            lang: self.lang,
        };
        let platform = self.platform;
        let (tx, rx) = mpsc::channel();
        let ctx = ctx.clone();
        std::thread::spawn(move || {
            let result = run_install(&opts, platform, &mut |pct, file| {
                let _ = tx.send(WorkerMsg::Progress(pct, file.to_string()));
                ctx.request_repaint();
            });
            let _ = tx.send(WorkerMsg::Finished(result.map(|_| opts.launch)));
            ctx.request_repaint();
        });
        self.receiver = Some(rx);
        self.page = Page::Installing { progress: 0, file: t(self.lang, "installing.preparing").to_string() };
    }

    fn poll_worker(&mut self) {
        let mut finished = None;
        if let Some(rx) = &self.receiver {
            while let Ok(msg) = rx.try_recv() {
                match msg {
                    WorkerMsg::Progress(pct, file) => {
                        if let Page::Installing { progress, file: current } = &mut self.page {
                            *progress = pct;
                            *current = file;
                        }
                    }
                    WorkerMsg::Finished(result) => finished = Some(result),
                }
            }
        }
        if let Some(result) = finished {
            self.receiver = None;
            self.page = match result {
                Ok(launched) => Page::Done { launched },
                Err(err) => Page::Error(err),
            };
        }
    }

    fn show_title_bar(&mut self, ctx: &egui::Context, ui: &mut egui::Ui) {
        let bar_rect = Rect::from_min_size(ui.cursor().min, Vec2::new(ui.available_width(), 46.0));
        let bar = ui.allocate_rect(bar_rect, egui::Sense::click_and_drag());
        if bar.drag_started() {
            ctx.send_viewport_cmd(egui::ViewportCommand::StartDrag);
        }
        let painter = ui.painter();
        painter.text(
            Pos2::new(bar_rect.left() + 18.0, bar_rect.center().y),
            egui::Align2::LEFT_CENTER,
            format!("Stemline Setup  ·  v{VERSION}"),
            egui::FontId::proportional(11.5),
            Color32::from_rgb(0x7C, 0x89, 0xA8),
        );
        // Close (X)
        let close_rect = Rect::from_center_size(Pos2::new(bar_rect.right() - 28.0, bar_rect.center().y), Vec2::new(28.0, 28.0));
        let close = ui.interact(close_rect, ui.scope_id().with("title-close"), egui::Sense::click());
        let close_color = if close.hovered() { TEXT } else { MUTED };
        let p = ui.painter();
        if close.hovered() {
            p.rect_filled(close_rect, 8.0, Color32::from_rgb(0x1A, 0x25, 0x3C));
        }
        let c = close_rect.center();
        let stroke = Stroke::new(1.6, close_color);
        p.line_segment([Pos2::new(c.x - 5.0, c.y - 5.0), Pos2::new(c.x + 5.0, c.y + 5.0)], stroke);
        p.line_segment([Pos2::new(c.x + 5.0, c.y - 5.0), Pos2::new(c.x - 5.0, c.y + 5.0)], stroke);
        if close.clicked() {
            ctx.send_viewport_cmd(egui::ViewportCommand::Close);
        }
        ui.advance_cursor_after_rect(bar_rect);
    }

    fn show_hero(&mut self, ctx: &egui::Context, ui: &mut egui::Ui) {
        if !self.textures_loaded {
            self.logo = texture_from_png(ctx, "stemline-logo", LOGO_PNG);
            self.banner = texture_from_png(ctx, "stemline-banner", BANNER_PNG);
            self.textures_loaded = true;
        }
        ui.add_space(2.0);
        // Language toggle: top-right of hero area.
        let full = ui.available_rect_before_wrap();
        let pill_size = Vec2::new(74.0, 30.0);
        let tr_rect = Rect::from_min_size(Pos2::new(full.right() - pill_size.x - 22.0, full.top() + 4.0), pill_size);
        let en_rect = Rect::from_min_size(Pos2::new(tr_rect.left() - pill_size.x - 4.0, full.top() + 4.0), pill_size);
        for (lang, rect, label) in [(Lang::En, en_rect, "English"), (Lang::Tr, tr_rect, "Türkçe")] {
            let resp = ui.interact(rect, ui.scope_id().with(("lang", lang.code())), egui::Sense::click());
            if resp.clicked() {
                self.lang = lang;
            }
            let active = self.lang == lang;
            let painter = ui.painter();
            painter.rect_filled(rect, 10.0, if active { Color32::from_rgb(0x17, 0x2A, 0x44) } else { Color32::from_rgb(0x0E, 0x16, 0x27) });
            painter.rect_stroke(rect, 10.0, Stroke::new(1.0, if active { blend(BLUE, GREEN, 0.5) } else { BORDER }), egui::StrokeKind::Inside);
            painter.text(rect.center(), egui::Align2::CENTER_CENTER, label, egui::FontId::proportional(11.5), if active { TEXT } else { MUTED });
        }

        ui.vertical_centered(|ui| {
            if let Some(logo) = &self.logo {
                ui.add(egui::Image::new(egui::load::SizedTexture::new(logo.id(), Vec2::new(76.0, 76.0))));
            }
            ui.add_space(6.0);
            if let Some(banner) = &self.banner {
                let size = Vec2::new(272.0, 272.0 * 272.0 / 984.0);
                ui.add(egui::Image::new(egui::load::SizedTexture::new(banner.id(), size)));
            }
        });
        ui.add_space(10.0);
        // Accent divider line
        let rect = ui.allocate_exact_size(Vec2::new(ui.available_width(), 2.0), egui::Sense::hover()).0;
        let line = Rect::from_center_size(rect.center(), Vec2::new(120.0, 2.0));
        gradient_rect(ui.painter(), line, BLUE, GREEN);
    }

    fn show_setup(&mut self, ctx: &egui::Context, ui: &mut egui::Ui) {
        let lang = self.lang;
        ui.label(RichText::new(t(lang, "welcome.tag").to_uppercase()).size(10.5).color(blend(BLUE, GREEN, 0.5)).strong());
        ui.add_space(2.0);
        ui.label(RichText::new(t(lang, "welcome.heading")).size(25.0).color(TEXT).strong());
        ui.label(RichText::new(t(lang, "welcome.sub")).size(12.0).color(MUTED));
        ui.add_space(12.0);

        ui.label(RichText::new(t(lang, "folder.label")).size(12.0).color(TEXT).strong());
        ui.add_space(4.0);
        let field = egui::Frame::new()
            .fill(FIELD)
            .stroke(Stroke::new(1.0, BORDER))
            .corner_radius(10)
            .inner_margin(egui::Margin::symmetric(10, 7));
        field.show(ui, |ui| {
            ui.set_width(ui.available_width());
            ui.add(
                egui::TextEdit::singleline(&mut self.dir_text)
                    .font(egui::FontId::proportional(12.5))
                    .text_color(TEXT)
                    .frame(egui::Frame::NONE)
                    .desired_width(f32::INFINITY),
            );
        });
        ui.label(RichText::new(t(lang, "folder.hint")).size(10.5).color(MUTED));
        ui.add_space(10.0);

        checkbox_row(ui, &mut self.shortcuts, t(lang, "shortcut.label"), t(lang, if self.platform == PlatformKind::Linux { "shortcut.hint.linux" } else { "shortcut.hint" }));
        ui.add_space(7.0);
        checkbox_row(ui, &mut self.launch, t(lang, "launch.label"), t(lang, "launch.hint"));
        ui.add_space(14.0);

        ui.horizontal(|ui| {
            ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                if gradient_button(ui, t(lang, "install"), 150.0).clicked() {
                    self.start_install(ctx);
                }
                ui.add_space(6.0);
                if ghost_button(ui, t(lang, "cancel"), 110.0).clicked() {
                    ctx.send_viewport_cmd(egui::ViewportCommand::Close);
                }
            });
        });
    }

    fn show_status(&mut self, ctx: &egui::Context, ui: &mut egui::Ui) {
        let lang = self.lang;
        match &self.page {
            Page::Installing { progress, file } => {
                ui.label(RichText::new(t(lang, "installing")).size(22.0).color(TEXT).strong());
                ui.add_space(12.0);
                let bar_rect = ui.allocate_exact_size(Vec2::new(ui.available_width(), 12.0), egui::Sense::hover()).0;
                ui.painter().rect_filled(bar_rect, 6.0, Color32::from_rgb(0x0C, 0x14, 0x24));
                let pct = (*progress).clamp(0, 100) as f32 / 100.0;
                let mut fill = bar_rect;
                fill.set_width((bar_rect.width() * pct).max(if pct > 0.0 { 12.0 } else { 0.0 }));
                if pct > 0.0 {
                    gradient_rect(&ui.painter().with_clip_rect(fill), fill, BLUE, GREEN);
                }
                ui.add_space(8.0);
                ui.horizontal(|ui| {
                    ui.label(RichText::new(file).size(11.0).color(MUTED));
                    ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                        ui.label(RichText::new(format!("{progress}%")).size(11.5).color(TEXT).strong());
                    });
                });
                ui.add_space(12.0);
                ui.label(RichText::new(format!("Stemline v{VERSION}")).size(10.5).color(Color32::from_rgb(0x6F, 0x7C, 0x9B)));
            }
            Page::Done { launched } => {
                ui.label(RichText::new(t(lang, "done.heading")).size(24.0).color(TEXT).strong());
                ui.add_space(4.0);
                ui.label(RichText::new(t(lang, "done.sub")).size(12.5).color(MUTED));
                if *launched {
                    ui.add_space(6.0);
                    ui.label(RichText::new(t(lang, "done.launched")).size(12.0).color(GREEN));
                }
                ui.add_space(18.0);
                ui.horizontal(|ui| {
                    ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                        if gradient_button(ui, t(lang, "done.finish"), 140.0).clicked() {
                            ctx.send_viewport_cmd(egui::ViewportCommand::Close);
                        }
                    });
                });
            }
            Page::Error(err) => {
                let frame = egui::Frame::new().fill(DANGER_BG).stroke(Stroke::new(1.0, Color32::from_rgb(0x70, 0x32, 0x46))).corner_radius(12).inner_margin(egui::Margin::same(12));
                frame.show(ui, |ui| {
                    ui.set_width(ui.available_width());
                    ui.label(RichText::new(t(lang, "error.heading")).size(17.0).color(DANGER).strong());
                    ui.add_space(4.0);
                    ui.label(RichText::new(err).size(12.0).color(DANGER));
                });
                ui.add_space(14.0);
                ui.horizontal(|ui| {
                    if ghost_button(ui, t(lang, "error.retry"), 130.0).clicked() {
                        self.page = Page::Setup;
                    }
                });
            }
            Page::Setup => {}
        }
    }
}

impl eframe::App for SetupApp {
    fn ui(&mut self, ui: &mut egui::Ui, _frame: &mut eframe::Frame) {
        let ctx = ui.ctx().clone();
        let ctx = &ctx;
        self.poll_worker();
        if matches!(self.page, Page::Installing { .. }) {
            ctx.request_repaint_after(Duration::from_millis(80));
        }
        ctx.set_visuals(egui::Visuals::dark());
        egui::CentralPanel::default()
            .frame(egui::Frame::new().fill(BG).inner_margin(egui::Margin::same(0)))
            .show(ui, |ui| {
                self.show_title_bar(ctx, ui);
                egui::Frame::new().inner_margin(egui::Margin::symmetric(30, 0)).show(ui, |ui| {
                    self.show_hero(ctx, ui);
                    let card = egui::Frame::new()
                        .fill(CARD)
                        .stroke(Stroke::new(1.0, BORDER))
                        .corner_radius(18)
                        .inner_margin(egui::Margin::same(22));
                    card.show(ui, |ui| {
                        ui.set_width(ui.available_width());
                        ui.set_min_height(190.0);
                        if matches!(self.page, Page::Setup) {
                            self.show_setup(ctx, ui);
                        } else {
                            self.show_status(ctx, ui);
                        }
                    });
                });
                // Footer pinned to bottom.
                let footer_rect = Rect::from_min_size(
                    Pos2::new(0.0, ui.max_rect().bottom() - 34.0),
                    Vec2::new(ui.max_rect().width(), 34.0),
                );
                ui.painter().text(
                    Pos2::new(footer_rect.center().x, footer_rect.center().y),
                    egui::Align2::CENTER_CENTER,
                    COPYRIGHT,
                    egui::FontId::proportional(11.0),
                    Color32::from_rgb(0x70, 0x7D, 0x9C),
                );
            });
    }
}

#[allow(dead_code)]
fn _assert_path(_: &Path) {}
