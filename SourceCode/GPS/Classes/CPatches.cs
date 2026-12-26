//Please, if you use this, share the improvements

using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    public class CPatches
    {
        //copy of the mainform address
        private readonly FormGPS mf;

        //list of patch data individual triangles
        public List<vec3> triangleList = new List<vec3>();

        //list of the list of patch data individual triangles for that entire section activity
        public List<List<vec3>> patchList = new List<List<vec3>>();

        //mapping
        public bool isDrawing = false;

        //points in world space that start and end of section are in
        public vec2 leftPoint, rightPoint;

        public int numTriangles = 0;
        private double lastPointS;

        /// <summary>
        /// Whether the implement cannot have worked its way from the one place to the other: the position jumped (a receiver
        /// gone wrong, a base moved). dt: seconds between the two; after a silence as far as it can have driven is a way worked.
        /// </summary>
        public static bool Jumped(double distanceM, double dt, double speedKmh) => distanceM > Math.Max(JumpM, 2 * Math.Abs(speedKmh) / 3.6 * dt);

        public const double JumpM = 20;
        public int currentStartSectionNum, currentEndSectionNum;
        public int newStartSectionNum, newEndSectionNum;

        //simple constructor, position is set in GPSWinForm_Load in FormGPS when creating new object
        public CPatches(FormGPS _f)
        {
            //constructor
            mf = _f;
            patchList.Capacity = 2048;
            //triangleList.Capacity =
        }

        public void TurnMappingOn(int j)
        {
            numTriangles = 0;

            //do not tally square meters on inital point, that would be silly
            if (!isDrawing)
            {
                //set the section bool to on
                isDrawing = true;

                //starting a new patch chunk so create a new triangle list
                triangleList = new List<vec3>(64);

                patchList.Add(triangleList);

                if (!mf.tool.isMultiColoredSections)
                {
                    triangleList.Add(new vec3(mf.sectionColorDay.R, mf.sectionColorDay.G, mf.sectionColorDay.B));
                }
                else
                {
                    if (mf.tool.isSectionsNotZones)
                        triangleList.Add(new vec3(mf.tool.secColors[j].R, mf.tool.secColors[j].G, mf.tool.secColors[j].B));
                    else
                        triangleList.Add(new vec3(mf.sectionColorDay.R, mf.sectionColorDay.G, mf.sectionColorDay.B));
                }

                leftPoint = mf.section[currentStartSectionNum].leftPoint;
                rightPoint = mf.section[currentEndSectionNum].rightPoint;

                //left side of triangle
                triangleList.Add(new vec3(leftPoint.easting, leftPoint.northing, 0));

                //Right side of triangle
                triangleList.Add(new vec3(rightPoint.easting, rightPoint.northing, 0));
                lastPointS = mf.secondsSinceStart;

                mf.patchCounter++;
            }
        }

        public void TurnMappingOff()
        {
            AddMappingPoint(0);

            isDrawing = false;
            numTriangles = 0;

            if (triangleList.Count > 4)
            {
                //save the triangle list in a patch list to add to saving file
                mf.patchSaveList.Add(triangleList);
            }
            else
            {
                triangleList.Clear();
                patchList.Remove(triangleList);   // (with several strips the last one need not be this one's)
            }
        }

        //every time a new fix, a new patch point from last point to this point
        //only need prev point on the first points of triangle strip that makes a box (2 triangles)

        public void AddMappingPoint(int j)
        {
            leftPoint = mf.section[currentStartSectionNum].leftPoint;
            rightPoint = mf.section[currentEndSectionNum].rightPoint;

            double dt = mf.secondsSinceStart - lastPointS;
            lastPointS = mf.secondsSinceStart;
            if (triangleList.Count > 2 && Jumped(FromLastPoint(), dt, mf.avgSpeed))
            {
                // nothing was worked in between: the strip ends where it was, a new one begins here
                if (triangleList.Count > 4) StartNextPatch(j);
                else
                {
                    triangleList[triangleList.Count - 2] = new vec3(leftPoint.easting, leftPoint.northing, 0);
                    triangleList[triangleList.Count - 1] = new vec3(rightPoint.easting, rightPoint.northing, 0);
                }
                return;
            }

            //add two triangles for next step.
            //left side

            //add the point to List
            triangleList.Add(new vec3(leftPoint.easting, leftPoint.northing, 0));

            //Right side
            triangleList.Add(new vec3(rightPoint.easting, rightPoint.northing, 0));

            //countExit the triangle pairs
            numTriangles++;

            //quick countExit
            int c = triangleList.Count - 1;

            //when closing a job the triangle patches all are emptied but the section delay keeps going.
            //Prevented by quick check. 4 points plus colour
            //if (c >= 5)
            {
                //calculate area of these 2 new triangles - AbsoluteValue of (Ax(By-Cy) + Bx(Cy-Ay) + Cx(Ay-By)/2)
                {
                    double temp = Math.Abs((triangleList[c].easting * (triangleList[c - 1].northing - triangleList[c - 2].northing))
                              + (triangleList[c - 1].easting * (triangleList[c - 2].northing - triangleList[c].northing))
                                  + (triangleList[c - 2].easting * (triangleList[c].northing - triangleList[c - 1].northing)));

                    temp += Math.Abs((triangleList[c - 1].easting * (triangleList[c - 2].northing - triangleList[c - 3].northing))
                              + (triangleList[c - 2].easting * (triangleList[c - 3].northing - triangleList[c - 1].northing))
                                  + (triangleList[c - 3].easting * (triangleList[c - 1].northing - triangleList[c - 2].northing)));

                    temp *= 0.5;
                    mf.fd.workedAreaTotal += temp;
                    mf.fd.workedAreaTotalUser += temp;
                }
            }

            if (numTriangles > 61) StartNextPatch(j);
        }

        // how far the middle of the strip moved since the last two points
        private double FromLastPoint()
        {
            vec3 left = triangleList[triangleList.Count - 2], right = triangleList[triangleList.Count - 1];
            double e = (leftPoint.easting + rightPoint.easting - left.easting - right.easting) / 2;
            double n = (leftPoint.northing + rightPoint.northing - left.northing - right.northing) / 2;
            return Math.Sqrt(e * e + n * n);
        }

        /// <summary>The minute save: what is painted so far goes to the file too, the painting goes on in a new patch.</summary>
        public void CutForSaving(int j)
        {
            if (isDrawing && numTriangles >= MinTrianglesToCut) StartNextPatch(j);
        }

        private const int MinTrianglesToCut = 8;   // fewer: standing or creeping, not worth a patch of its own

        private void StartNextPatch(int j)
        {
            numTriangles = 0;

            //save the cutoff patch to be saved later
            mf.patchSaveList.Add(triangleList);

            triangleList = new List<vec3>(64);

            patchList.Add(triangleList);

            //Add Patch colour
            // secColors only has 16 entries: zones (up to 64 patches) use the single colour
            if (!mf.tool.isMultiColoredSections || !mf.tool.isSectionsNotZones || j >= mf.tool.secColors.Length)
                triangleList.Add(new vec3(mf.sectionColorDay.R, mf.sectionColorDay.G, mf.sectionColorDay.B));
            else
                triangleList.Add(new vec3(mf.tool.secColors[j].R, mf.tool.secColors[j].G, mf.tool.secColors[j].B));

            //add the points to List, yes its more points, but breaks up patches for culling
            triangleList.Add(new vec3(leftPoint.easting, leftPoint.northing, 0));
            triangleList.Add(new vec3(rightPoint.easting, rightPoint.northing, 0));
        }
    }
}