package com.eyerest.app.ui

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

@Composable
fun Card(modifier: Modifier = Modifier, colors: List<Color> = LocalPalette.current.card, edge: Color = LocalPalette.current.line, content: @Composable ColumnScope.() -> Unit) =
    Column(modifier.fillMaxWidth().clip(RoundedCornerShape(20.dp)).background(Brush.linearGradient(colors)).border(1.dp, edge, RoundedCornerShape(20.dp)).padding(18.dp), content = content)

@Composable
fun Label(text: String, color: Color = LocalPalette.current.muted) =
    Text(text.uppercase(), color = color, fontSize = 13.sp, modifier = Modifier.padding(bottom = 12.dp).semantics { heading() })

@Composable
fun Tile(modifier: Modifier = Modifier, content: @Composable ColumnScope.() -> Unit) {
    val p = LocalPalette.current
    Column(modifier.clip(RoundedCornerShape(14.dp)).background(p.tile).border(1.dp, p.line, RoundedCornerShape(14.dp)).padding(12.dp, 9.dp), content = content)
}

@Composable
fun Figure(label: String, value: String, modifier: Modifier = Modifier, detail: String? = null, color: Color = LocalPalette.current.text) =
    Tile(modifier.semantics(mergeDescendants = true) {}) {
        Text(label, color = LocalPalette.current.muted, fontSize = 12.5.sp)
        Text(value, color = color, fontSize = 20.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
        if (detail != null) Text(detail, color = LocalPalette.current.muted, fontSize = 12.sp)
    }

@Composable
fun Action(text: String, modifier: Modifier = Modifier, primary: Boolean = false, enabled: Boolean = true, color: Color = LocalPalette.current.text, onClick: () -> Unit) {
    val p = LocalPalette.current
    val back = if (primary) p.accentFill else p.secondary
    Button(onClick, modifier, enabled, shape = RoundedCornerShape(12.dp), border = BorderStroke(1.dp, if (primary) back else p.line),
        contentPadding = PaddingValues(16.dp, 10.dp),
        colors = ButtonDefaults.buttonColors(back, if (primary) p.onAccent else color, back.copy(alpha = 0.45f), p.text.copy(alpha = 0.6f))) {
        Text(text, fontWeight = FontWeight.SemiBold)
    }
}

@Composable
fun <T> Chips(values: List<T>, selected: T?, text: (T) -> String, onSelect: (T) -> Unit) {
    val p = LocalPalette.current
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        for (value in values) {
            val on = value == selected
            Text(text(value), color = if (on) p.onAccent else p.text, modifier = Modifier.clip(RoundedCornerShape(12.dp))
                .selectable(on, role = Role.RadioButton) { onSelect(value) }
                .background(if (on) p.accentFill else Color.Transparent)
                .border(1.dp, if (on) p.accentFill else p.edge.copy(alpha = 0.6f), RoundedCornerShape(12.dp))
                .heightIn(min = 40.dp).padding(14.dp, 9.dp).wrapContentHeight())
        }
    }
}

@Composable
fun Toggle(text: String, on: Boolean, note: String? = null, onChange: (Boolean) -> Unit) {
    val p = LocalPalette.current
    Row(Modifier.fillMaxWidth().toggleable(on, role = Role.Switch, onValueChange = onChange).padding(vertical = 9.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f).padding(end = 12.dp)) {
            Text(text, fontWeight = FontWeight.SemiBold)
            if (note != null) Text(note, color = p.muted, fontSize = 13.sp)
        }
        Switch(on, null, colors = SwitchDefaults.colors(p.onAccent, p.accentFill, uncheckedThumbColor = p.text, uncheckedTrackColor = p.surface, uncheckedBorderColor = p.edge))
    }
}
